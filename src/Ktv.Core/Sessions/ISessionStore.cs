namespace Ktv.Core.Sessions;

/// <summary>
/// Серверное хранилище сессий модулей, у которых учётные данные меняются (ротация refresh-токена Kinopub).
/// Значение непрозрачно для хранилища; реализация обязана хранить его зашифрованным.
/// </summary>
public interface ISessionStore
{
    /// <summary>Значение сессии или <c>null</c>, если её нет или срок истёк.</summary>
    Task<string?> GetAsync(string id, CancellationToken cancellationToken);

    /// <summary>Создать или заменить сессию.</summary>
    Task SetAsync(string id, string value, DateTimeOffset expiresAt, CancellationToken cancellationToken);

    /// <summary>Удалить сессию (выход, отозванный токен).</summary>
    Task DeleteAsync(string id, CancellationToken cancellationToken);
}
