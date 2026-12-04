using System.Net;
using System.Text.Json;
using Ktv.Core.Security;
using Ktv.Modules.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ktv.Modules.Filmix;

/// <summary>
/// HTTP-клиент неофициального mobile API Filmix v2. Каждый запрос несёт «отпечаток устройства» в query.
/// Токен в query → URL логируется только через <see cref="SecretMasker"/>.
/// </summary>
internal sealed partial class FilmixApi(HttpClient http, IMemoryCache cache, IOptions<FilmixOptions> options, ILogger<FilmixApi> logger)
{
    private const string HostCacheKey = "fmx:host";
    private FilmixOptions O => options.Value;

    /// <summary>GET метода API. <paramref name="apiBase"/> — база, на которой выдан токен; иначе рабочее зеркало.</summary>
    public async Task<JsonElement> GetAsync(string method, IEnumerable<KeyValuePair<string, string?>> query, FilmixDevice device, string? apiBase, CancellationToken ct)
    {
        var host = apiBase ?? await ResolveHostAsync(ct).ConfigureAwait(false);
        var url = BuildUrl(host, method, query, device);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(O.RequestTimeout);

        HttpResponseMessage response;
        try
        {
            response = await http.GetAsync(url, HttpCompletionOption.ResponseContentRead, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            cache.Remove(HostCacheKey);
            throw new TimeoutException($"Filmix {method}: нет ответа за {O.RequestTimeout.TotalSeconds:0} с.");
        }
        catch (HttpRequestException ex)
        {
            cache.Remove(HostCacheKey);
            throw new ModuleUpstreamException($"Filmix {method}: {ex.HttpRequestError}", ex);
        }

        using (response)
        {
            if (device.Token is not null && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new ModuleUnauthorizedException("Filmix отклонил токен устройства.");
            if (!response.IsSuccessStatusCode)
                throw new ModuleUpstreamException($"Filmix {method}: HTTP {(int)response.StatusCode}.");

            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            JsonElement root;
            try { root = JsonDocument.Parse(body).RootElement.Clone(); }
            catch (JsonException ex) { throw new ModuleUpstreamException($"Filmix {method}: ответ не JSON.", ex); }

            // Ошибки бывают в теле при HTTP 200: {"error":{"user_message"|"message":..., "code": N}}.
            if (root.ValueKind == JsonValueKind.Object && root.Prop("error") is { } error && error.ValueKind != JsonValueKind.False)
            {
                var message = error.ValueKind == JsonValueKind.Object ? error.Str("user_message") ?? error.Str("message") : FilmixJson.AsString(error);
                var code = error.ValueKind == JsonValueKind.Object ? error.Int("code") : null;
                LogApiError(logger, method, code, SecretMasker.MaskText(message));
                // TODO: verify live — коды ошибок отвязанного устройства неизвестны; 401/403 трактуем как «войти заново».
                if (device.Token is not null && code is 401 or 403)
                    throw new ModuleUnauthorizedException("Filmix: устройство отвязано.");
                throw new FilmixApiException(method, code, message);
            }
            return root;
        }
    }

    /// <summary>Рабочее зеркало API: первое, ответившее на <c>check_update</c> полем <c>version</c>. Кэш 30 минут.</summary>
    public async Task<string> ResolveHostAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(HostCacheKey, out string? cached) && cached is not null) return cached;
        var guest = new FilmixDevice(GuestDeviceId, null);
        foreach (var candidate in O.Hosts)
        {
            var host = candidate.EndsWith('/') ? candidate : candidate + "/";
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                using var response = await http.GetAsync(BuildUrl(host, "check_update", [], guest), timeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) continue;
                var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.Prop("version") is null) continue; // TODO: verify live — признак живого API
                cache.Set(HostCacheKey, host, TimeSpan.FromMinutes(30));
                return host;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException && !ct.IsCancellationRequested)
            {
                LogHostFailed(logger, host, ex.GetType().Name);
            }
        }
        throw new ModuleUpstreamException("Filmix: ни одно зеркало API не отвечает.");
    }

    /// <summary>id устройства для гостевых запросов.</summary>
    public string GuestDeviceId { get; } = string.IsNullOrWhiteSpace(options.Value.GuestDeviceId) ? FilmixDevice.NewDeviceId() : options.Value.GuestDeviceId!;

    /// <summary>Собрать URL с отпечатком устройства.</summary>
    public string BuildUrl(string host, string method, IEnumerable<KeyValuePair<string, string?>> query, FilmixDevice device)
    {
        var pairs = new List<KeyValuePair<string, string?>>(query)
        {
            new("user_dev_apk", O.ApkVersion),
            new("user_dev_id", device.DeviceId),
            new("user_dev_name", O.DeviceName),
            new("user_dev_os", O.DeviceOs),
            new("user_dev_vendor", O.DeviceVendor),
            new("user_dev_token", device.Token ?? ""),
            new("app_lang", "ru_RU"),
        };
        var qs = string.Join('&', pairs.Where(p => p.Value is not null).Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value!)}"));
        return $"{host.TrimEnd('/')}/{method}?{qs}";
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Filmix {Method} error {Code}: {Message}")]
    private static partial void LogApiError(ILogger logger, string method, int? code, string message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Filmix mirror {Host} unavailable: {Error}")]
    private static partial void LogHostFailed(ILogger logger, string host, string error);
}

/// <summary>Filmix вернул ошибку в теле ответа.</summary>
internal sealed class FilmixApiException(string method, int? code, string? message)
    : ModuleUpstreamException($"Filmix {method}: ошибка {code}: {message}")
{
    public int? Code { get; } = code;
}
