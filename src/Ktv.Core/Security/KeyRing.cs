using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Ktv.Core.Security;

/// <summary>
/// Набор ключей AES-256 с идентификаторами (<c>kid</c>) для ротации: шифруем активным, расшифровываем любым известным.
/// Формат переменной окружения <c>KTV_KEYS</c>: <c>k2:BASE64;k1:BASE64</c>; активный ключ — <c>KTV_ACTIVE_KEY</c> (по умолчанию первый).
/// </summary>
public sealed partial class KeyRing
{
    private readonly Dictionary<string, byte[]> _keys;

    /// <summary>Создать из словаря kid → 32 байта.</summary>
    public KeyRing(IReadOnlyDictionary<string, byte[]> keys, string activeKid, bool isEphemeral = false)
    {
        if (keys.Count == 0) throw new ArgumentException("Нужен хотя бы один ключ.", nameof(keys));
        foreach (var (kid, key) in keys)
        {
            if (!KidPattern().IsMatch(kid)) throw new ArgumentException($"kid '{kid}' должен быть [a-z0-9]{{1,8}}.", nameof(keys));
            if (key.Length != 32) throw new ArgumentException($"Ключ '{kid}' должен быть 32 байта (AES-256).", nameof(keys));
        }
        if (!keys.ContainsKey(activeKid)) throw new ArgumentException($"Активный ключ '{activeKid}' не найден.", nameof(activeKid));
        _keys = keys.ToDictionary(k => k.Key, k => k.Value.ToArray());
        ActiveKid = activeKid;
        IsEphemeral = isEphemeral;
    }

    /// <summary>Идентификатор активного ключа.</summary>
    public string ActiveKid { get; }

    /// <summary>Ключ сгенерирован при старте: токены не переживут перезапуск.</summary>
    public bool IsEphemeral { get; }

    [GeneratedRegex("^[a-z0-9]{1,8}$")]
    private static partial Regex KidPattern();

    /// <summary>Ключ по kid.</summary>
    public bool TryGet(string kid, out byte[] key) => _keys.TryGetValue(kid, out key!);

    /// <summary>Активный ключ.</summary>
    public byte[] Active => _keys[ActiveKid];

    /// <summary>Разобрать строку <c>kid:base64;kid:base64</c>. Пусто — эфемерный случайный ключ.</summary>
    public static KeyRing Parse(string? keys, string? activeKid)
    {
        if (string.IsNullOrWhiteSpace(keys))
            return new KeyRing(new Dictionary<string, byte[]> { ["eph"] = RandomNumberGenerator.GetBytes(32) }, "eph", isEphemeral: true);

        var dict = new Dictionary<string, byte[]>();
        string? first = null;
        foreach (var part in keys.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = part.IndexOf(':');
            if (colon <= 0) throw new FormatException("KTV_KEYS: ожидается kid:base64.");
            var kid = part[..colon];
            dict[kid] = Convert.FromBase64String(part[(colon + 1)..]);
            first ??= kid;
        }
        return new KeyRing(dict, string.IsNullOrWhiteSpace(activeKid) ? first! : activeKid);
    }

    /// <summary>Сгенерировать новую строку ключа для KTV_KEYS.</summary>
    public static string Generate(string kid = "k1") => $"{kid}:{Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))}";
}
