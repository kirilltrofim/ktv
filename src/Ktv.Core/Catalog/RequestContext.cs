using Ktv.Modules.Abstractions;

namespace Ktv.Core.Catalog;

/// <summary>Контекст запроса Reelo: учётные данные модулей из токена и настройки пользователя.</summary>
/// <param name="Credentials">moduleKey → credential. Пусто — гость.</param>
/// <param name="Settings">Несекретные настройки из <c>X-Reelo-Settings</c>.</param>
public sealed record RequestContext(IReadOnlyDictionary<string, string> Credentials, IReadOnlyDictionary<string, string> Settings)
{
    /// <summary>Гость.</summary>
    public static RequestContext Anonymous { get; } = new(new Dictionary<string, string>(), new Dictionary<string, string>());

    /// <summary>Контекст для конкретного модуля.</summary>
    public ModuleContext For(IKtvModule module) =>
        new(Credentials.TryGetValue(module.Key, out var c) ? c : null, Settings);
}
