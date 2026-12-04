using Ktv.Core.Ids;
using Ktv.Modules.Abstractions;

namespace Ktv.Core.Catalog;

/// <summary>Подключённые модули в порядке приоритета.</summary>
public sealed class ModuleRegistry
{
    private readonly Dictionary<string, IKtvModule> _byKey;

    /// <summary>Создать.</summary>
    public ModuleRegistry(IEnumerable<IKtvModule> modules)
    {
        Modules = modules.ToList();
        _byKey = new Dictionary<string, IKtvModule>(StringComparer.Ordinal);
        foreach (var m in Modules)
        {
            if (!KtvId.ModuleKeyPattern().IsMatch(m.Key)) throw new InvalidOperationException($"Недопустимый ключ модуля '{m.Key}'.");
            if (m.Key == "kp") throw new InvalidOperationException("Ключ 'kp' занят: в Reelo {kp} — КиноПоиск.");
            if (!_byKey.TryAdd(m.Key, m)) throw new InvalidOperationException($"Модуль '{m.Key}' подключён дважды.");
        }
    }

    /// <summary>Модули.</summary>
    public IReadOnlyList<IKtvModule> Modules { get; }

    /// <summary>Модуль по ключу.</summary>
    public IKtvModule? Find(string key) => _byKey.GetValueOrDefault(key);

    /// <summary>Модуль, отвечающий за вход (фаза 1: первый с device-code).</summary>
    public IKtvModule? LinkModule => Modules.FirstOrDefault(m => m.Capabilities.Link);
}
