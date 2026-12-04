using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ktv.Core.Security;

/// <summary>
/// Токен Reelo (stateless): зашифрованный набор учётных данных модулей <c>{ moduleKey → credential }</c>.
/// Учётные данные модуль формирует сам (Filmix: devId + devToken + apiBase).
/// Для модулей с ротацией (Kinopub) credential будет id серверной сессии в <c>ISessionStore</c> — фаза 2.
/// </summary>
public sealed class ReeloTokens(Sealer sealer, TimeProvider time)
{
    private const string TokenPurpose = "token";
    private const string SessionPurpose = "link-session";

    /// <summary>Выпустить токен.</summary>
    public string Issue(IReadOnlyDictionary<string, string> credentials) =>
        sealer.Seal(TokenPurpose, JsonSerializer.Serialize(new TokenPayload(1, credentials.ToDictionary(), time.GetUtcNow().ToUnixTimeSeconds())));

    /// <summary>Прочитать токен. <c>null</c> — недействителен (→ 401).</summary>
    public IReadOnlyDictionary<string, string>? Read(string? token)
    {
        var json = sealer.Unseal(TokenPurpose, token);
        if (json is null) return null;
        try { return JsonSerializer.Deserialize<TokenPayload>(json)?.Modules; }
        catch (JsonException) { return null; }
    }

    /// <summary>Упаковать состояние входа (<c>session</c> для Reelo).</summary>
    public string SealLink(string moduleKey, string state, TimeSpan expiresIn) =>
        sealer.Seal(SessionPurpose, JsonSerializer.Serialize(new LinkPayload(moduleKey, state, time.GetUtcNow().Add(expiresIn).ToUnixTimeSeconds())));

    /// <summary>Распаковать состояние входа.</summary>
    public LinkSession? ReadLink(string? session)
    {
        var json = sealer.Unseal(SessionPurpose, session);
        if (json is null) return null;
        try
        {
            var p = JsonSerializer.Deserialize<LinkPayload>(json);
            return p is null ? null : new LinkSession(p.Module, p.State, DateTimeOffset.FromUnixTimeSeconds(p.Exp) <= time.GetUtcNow());
        }
        catch (JsonException) { return null; }
    }

    private sealed record TokenPayload(
        [property: JsonPropertyName("v")] int Version,
        [property: JsonPropertyName("m")] Dictionary<string, string> Modules,
        [property: JsonPropertyName("iat")] long IssuedAt);

    private sealed record LinkPayload(
        [property: JsonPropertyName("m")] string Module,
        [property: JsonPropertyName("s")] string State,
        [property: JsonPropertyName("exp")] long Exp);
}

/// <summary>Состояние входа.</summary>
/// <param name="ModuleKey">Модуль.</param>
/// <param name="State">Состояние модуля.</param>
/// <param name="IsExpired">Истекло.</param>
public sealed record LinkSession(string ModuleKey, string State, bool IsExpired);
