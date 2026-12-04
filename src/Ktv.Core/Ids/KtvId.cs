using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Ktv.Core.Ids;

/// <summary>
/// Схема ID элементов, рядов и разделов: <c>{moduleKey}.{localId}</c>, например <c>fmx.12345</c>.
/// Двоеточие запрещено контрактом Reelo (<c>[A-Za-z0-9_.-]</c>, 1–64): внутри приложения id становится <c>src:&lt;источник&gt;:&lt;id&gt;</c>.
/// </summary>
public static partial class KtvId
{
    /// <summary>Максимальная длина id.</summary>
    public const int MaxLength = 64;

    /// <summary>Допустимый id элемента Reelo.</summary>
    [GeneratedRegex("^[A-Za-z0-9_.-]{1,64}$")]
    public static partial Regex ReeloIdPattern();

    /// <summary>Допустимый ключ модуля.</summary>
    [GeneratedRegex("^[a-z0-9]{1,8}$")]
    public static partial Regex ModuleKeyPattern();

    /// <summary>Собрать id. Бросает <see cref="ArgumentException"/>, если результат нарушает контракт.</summary>
    public static string Compose(string moduleKey, string localId)
    {
        if (!ModuleKeyPattern().IsMatch(moduleKey))
            throw new ArgumentException($"Недопустимый ключ модуля '{moduleKey}'.", nameof(moduleKey));
        var id = $"{moduleKey}.{localId}";
        if (localId.Length == 0 || !ReeloIdPattern().IsMatch(id))
            throw new ArgumentException($"Локальный id '{localId}' даёт недопустимый id Reelo.", nameof(localId));
        return id;
    }

    /// <summary>Разобрать id на ключ модуля и локальный id.</summary>
    public static bool TryParse(string? id, [NotNullWhen(true)] out string? moduleKey, [NotNullWhen(true)] out string? localId)
    {
        moduleKey = null;
        localId = null;
        if (id is null || !ReeloIdPattern().IsMatch(id)) return false;
        var dot = id.IndexOf('.');
        if (dot <= 0 || dot == id.Length - 1) return false;
        var key = id[..dot];
        if (!ModuleKeyPattern().IsMatch(key)) return false;
        moduleKey = key;
        localId = id[(dot + 1)..];
        return true;
    }
}
