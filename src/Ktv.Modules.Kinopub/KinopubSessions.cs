using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Ktv.Core.Sessions;
using Ktv.Modules.Abstractions;

namespace Ktv.Modules.Kinopub;

/// <summary>
/// Сессии Kinopub на сервере. В токене Reelo лежит только случайный id сессии; access/refresh — в
/// <see cref="ISessionStore"/> (зашифрованы). Refresh ротируется при каждом обновлении, поэтому
/// обновление одной сессии идёт строго по одному.
/// </summary>
internal sealed class KinopubSessions(ISessionStore store, KinopubApi api, TimeProvider time)
{
    /// <summary>refresh_token живёт 30 дней; каждое обновление продлевает сессию.</summary>
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan RefreshSkew = TimeSpan.FromSeconds(60);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    private sealed record Stored(string Access, string Refresh, DateTimeOffset AccessExpires);

    /// <summary>Создать сессию после входа и вернуть её id (идёт в токен Reelo).</summary>
    public async Task<string> CreateAsync(KinopubTokens tokens, CancellationToken ct)
    {
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        await SaveAsync(id, tokens, ct).ConfigureAwait(false);
        return id;
    }

    /// <summary>Действующий access_token сессии; при <paramref name="forceRefresh"/> или скором истечении — обновлённый.</summary>
    public async Task<string> GetAccessTokenAsync(string sessionId, bool forceRefresh, CancellationToken ct)
    {
        var current = await LoadAsync(sessionId, ct).ConfigureAwait(false);
        if (!forceRefresh && current.AccessExpires - RefreshSkew > time.GetUtcNow()) return current.Access;

        var gate = _locks.GetOrAdd(sessionId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Пока ждали, сессию мог обновить параллельный запрос.
            var latest = await LoadAsync(sessionId, ct).ConfigureAwait(false);
            if (latest.Access != current.Access && latest.AccessExpires - RefreshSkew > time.GetUtcNow()) return latest.Access;

            var tokens = await api.RefreshAsync(latest.Refresh, ct).ConfigureAwait(false);
            if (tokens is null)
            {
                await store.DeleteAsync(sessionId, ct).ConfigureAwait(false);
                throw new ModuleUnauthorizedException("Kinopub: refresh_token отклонён, нужен повторный вход.");
            }
            await SaveAsync(sessionId, tokens, ct).ConfigureAwait(false);
            return tokens.AccessToken;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<Stored> LoadAsync(string sessionId, CancellationToken ct)
    {
        var json = await store.GetAsync(sessionId, ct).ConfigureAwait(false)
            ?? throw new ModuleUnauthorizedException("Kinopub: сессия не найдена или истекла.");
        return JsonSerializer.Deserialize<Stored>(json) ?? throw new ModuleUnauthorizedException("Kinopub: повреждённая сессия.");
    }

    private Task SaveAsync(string id, KinopubTokens tokens, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var stored = new Stored(tokens.AccessToken, tokens.RefreshToken, now + tokens.ExpiresIn);
        return store.SetAsync(id, JsonSerializer.Serialize(stored), now + SessionLifetime, ct);
    }
}
