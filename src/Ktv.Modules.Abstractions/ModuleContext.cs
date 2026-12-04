namespace Ktv.Modules.Abstractions;

/// <summary>Контекст запроса к модулю.</summary>
/// <param name="Credential">Учётные данные модуля, которые он сам вернул в <see cref="LinkPoll.Credential"/>; <c>null</c> — гость.</param>
/// <param name="Settings">Несекретные настройки пользователя из Reelo (заголовок <c>X-Reelo-Settings</c>).</param>
public sealed record ModuleContext(string? Credential, IReadOnlyDictionary<string, string> Settings)
{
    /// <summary>Гость без настроек.</summary>
    public static ModuleContext Anonymous { get; } = new(null, new Dictionary<string, string>());

    /// <summary>Есть ли учётные данные.</summary>
    public bool IsAuthenticated => Credential is not null;
}
