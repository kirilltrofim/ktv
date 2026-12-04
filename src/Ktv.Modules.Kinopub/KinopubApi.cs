using System.Net;
using System.Text.Json;
using Ktv.Modules.Abstractions;
using Microsoft.Extensions.Options;

namespace Ktv.Modules.Kinopub;

/// <summary>Ответ OAuth2 с токенами.</summary>
internal sealed record KinopubTokens(string AccessToken, string RefreshToken, TimeSpan ExpiresIn);

/// <summary>Результат опроса device flow: токены, ожидание или ошибка OAuth (<c>error</c>).</summary>
internal sealed record KinopubDevicePoll(KinopubTokens? Tokens, string? Error);

/// <summary>
/// HTTP-клиент Kinopub API v1.3. <c>access_token</c>, <c>client_secret</c>, <c>refresh_token</c> и <c>code</c>
/// идут в query string — логирование только через маскирующий обработчик.
/// </summary>
internal sealed class KinopubApi(HttpClient http, IOptions<KinopubOptions> options)
{
    private KinopubOptions O => options.Value;

    /// <summary>Шаг 1 device flow: <c>code</c>, <c>user_code</c>, <c>verification_uri</c>.</summary>
    public async Task<JsonElement> DeviceCodeAsync(CancellationToken ct)
    {
        var (status, body) = await SendAsync(HttpMethod.Post, "oauth2/device", Client([("grant_type", "device_code")]), ct).ConfigureAwait(false);
        if (status != HttpStatusCode.OK) throw new ModuleUpstreamException($"Kinopub oauth2/device: HTTP {(int)status} {body.Str("error")}");
        return body;
    }

    /// <summary>Шаг 2 device flow: токены или <c>authorization_pending</c>.</summary>
    public async Task<KinopubDevicePoll> DeviceTokenAsync(string code, CancellationToken ct)
    {
        var (status, body) = await SendAsync(HttpMethod.Post, "oauth2/device", Client([("grant_type", "device_token"), ("code", code)]), ct).ConfigureAwait(false);
        if (status == HttpStatusCode.OK) return new(ParseTokens(body), null);
        if ((int)status is >= 400 and < 500) return new(null, body.Str("error") ?? "unknown");
        throw new ModuleUpstreamException($"Kinopub device_token: HTTP {(int)status}.");
    }

    /// <summary>Обновление: старые токены после него недействительны (ротация). <c>null</c> — refresh отклонён.</summary>
    public async Task<KinopubTokens?> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        var (status, body) = await SendAsync(HttpMethod.Post, "oauth2/token", Client([("grant_type", "refresh_token"), ("refresh_token", refreshToken)]), ct).ConfigureAwait(false);
        if (status == HttpStatusCode.OK) return ParseTokens(body);
        if ((int)status is >= 400 and < 500) return null;
        throw new ModuleUpstreamException($"Kinopub refresh: HTTP {(int)status}.");
    }

    /// <summary>GET метода API с <c>access_token</c>. 401 → <see cref="ModuleUnauthorizedException"/>.</summary>
    public async Task<JsonElement> GetAsync(string path, IEnumerable<(string Key, string? Value)> query, string accessToken, CancellationToken ct)
    {
        var (status, body) = await SendAsync(HttpMethod.Get, path, [.. query, ("access_token", accessToken)], ct).ConfigureAwait(false);
        if (status == HttpStatusCode.Unauthorized) throw new ModuleUnauthorizedException("Kinopub отклонил access_token.");
        if (status == HttpStatusCode.NotFound) throw new KeyNotFoundException(path);
        if (status != HttpStatusCode.OK) throw new ModuleUpstreamException($"Kinopub {path}: HTTP {(int)status}.");
        return body;
    }

    /// <summary>Назвать устройство в аккаунте (желательно сразу после входа). Ошибки не критичны.</summary>
    public async Task NotifyDeviceAsync(string accessToken, DeviceInfo device, CancellationToken ct)
    {
        // TODO: verify live — имена полей /v1/device/notify (title, hardware, software).
        try
        {
            await SendAsync(HttpMethod.Post, "v1/device/notify",
                [("access_token", accessToken), ("title", O.DeviceTitle), ("hardware", device.Model ?? device.Platform), ("software", device.Os)], ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ModuleUpstreamException or TimeoutException) { }
    }

    private List<(string, string?)> Client(IEnumerable<(string, string?)> query) =>
        [("client_id", O.ClientId), ("client_secret", O.ClientSecret), .. query];

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string path, IEnumerable<(string Key, string? Value)> query, CancellationToken ct)
    {
        var qs = string.Join('&', query.Where(p => p.Value is not null).Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value!)}"));
        var url = new Uri(new Uri(O.ApiBase.TrimEnd('/') + "/"), qs.Length > 0 ? $"{path}?{qs}" : path);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(O.RequestTimeout);
        try
        {
            using var request = new HttpRequestMessage(method, url);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            JsonElement body;
            try { body = text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone(); }
            catch (JsonException) when (!response.IsSuccessStatusCode) { body = default; }
            catch (JsonException ex) { throw new ModuleUpstreamException($"Kinopub {path}: ответ не JSON.", ex); }
            return (response.StatusCode, body);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"Kinopub {path}: нет ответа за {O.RequestTimeout.TotalSeconds:0} с.");
        }
        catch (HttpRequestException ex)
        {
            throw new ModuleUpstreamException($"Kinopub {path}: {ex.HttpRequestError}", ex);
        }
    }

    private static KinopubTokens ParseTokens(JsonElement body) => new(
        body.Str("access_token") ?? throw new ModuleUpstreamException("Kinopub: нет access_token."),
        body.Str("refresh_token") ?? throw new ModuleUpstreamException("Kinopub: нет refresh_token."),
        TimeSpan.FromSeconds(body.Int("expires_in") ?? 3600));
}
