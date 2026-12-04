using System.Buffers.Text;
using System.Text.Json;
using Ktv.Core.Catalog;
using Ktv.Core.Security;
using Microsoft.Extensions.Primitives;

namespace Ktv.Api;

/// <summary>HTTP-обвязка контракта Reelo: CORS, Cache-Control, токен и настройки из заголовков.</summary>
internal static class ReeloHttp
{
    private const string AllowHeaders = "Authorization, Content-Type, X-Reelo-Settings, X-Reelo-Secrets";

    /// <summary>
    /// CORS для всех ответов (LG грузит приложение с file://): <c>Access-Control-Allow-Origin: *</c>,
    /// <c>OPTIONS</c> → 204. Авторизованные ответы — <c>Cache-Control: no-store</c>.
    /// </summary>
    public static IApplicationBuilder UseReeloHttp(this IApplicationBuilder app) => app.Use(async (http, next) =>
    {
        var headers = http.Response.Headers;
        headers.AccessControlAllowOrigin = "*";
        headers.AccessControlAllowHeaders = AllowHeaders;
        headers.AccessControlAllowMethods = "GET, POST, OPTIONS";
        headers.AccessControlMaxAge = "86400";
        if (HttpMethods.IsOptions(http.Request.Method))
        {
            http.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        var authorized = !StringValues.IsNullOrEmpty(http.Request.Headers.Authorization);
        http.Response.OnStarting(() =>
        {
            if (authorized || HttpMethods.IsPost(http.Request.Method)) headers.CacheControl = "no-store";
            else if (StringValues.IsNullOrEmpty(headers.CacheControl)) headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });
        await next(http);
    });

    /// <summary>Публичный кэш для неавторизованного ответа (клиент Reelo и так кэширует по своим правилам).</summary>
    public static void CachePublic(this HttpContext http, TimeSpan maxAge)
    {
        if (StringValues.IsNullOrEmpty(http.Request.Headers.Authorization))
            http.Response.Headers.CacheControl = $"public, max-age={(int)maxAge.TotalSeconds}";
    }

    /// <summary>Контекст запроса: токен Reelo → учётные данные модулей; <c>X-Reelo-Settings</c> → настройки.</summary>
    public static RequestContext Context(this HttpContext http)
    {
        var tokens = http.RequestServices.GetRequiredService<ReeloTokens>();
        var credentials = new Dictionary<string, string>();
        var auth = http.Request.Headers.Authorization.ToString();
        if (auth.Length > 0)
        {
            if (!auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                throw new KtvUnauthorizedException("Ожидается Authorization: Bearer.");
            credentials = tokens.Read(auth[7..].Trim())?.ToDictionary()
                ?? throw new KtvUnauthorizedException("Токен недействителен: войдите заново.");
        }
        return new RequestContext(credentials, Settings(http.Request.Headers["X-Reelo-Settings"]));
    }

    private static Dictionary<string, string> Settings(StringValues header)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var value = header.ToString();
        if (value.Length is 0 or > 16384) return result;
        try
        {
            using var doc = JsonDocument.Parse(Base64Url.DecodeFromChars(value));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                var s = p.Value.ValueKind switch
                {
                    JsonValueKind.String => p.Value.GetString(),
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    JsonValueKind.Number => p.Value.GetRawText(),
                    _ => null,
                };
                if (s is not null) result[p.Name] = s;
            }
        }
        catch (Exception ex) when (ex is FormatException or JsonException) { }
        return result;
    }
}
