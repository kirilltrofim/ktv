using System.Text.RegularExpressions;

namespace Ktv.Core.Security;

/// <summary>
/// Маскирование секретов перед логированием. Filmix передаёт токен в query string (<c>user_dev_token</c>),
/// поэтому любой URL перед записью в лог проходит через <see cref="MaskUrl(string?)"/>.
/// </summary>
public static partial class SecretMasker
{
    /// <summary>Подстановка вместо секрета.</summary>
    public const string Mask = "***";

    /// <summary>Имена query-параметров, значения которых маскируются (без учёта регистра).</summary>
    public static IReadOnlySet<string> SensitiveKeys { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "user_dev_token", "token", "access_token", "refresh_token", "client_secret", "code", "device_code",
        "session", "password", "api_key", "apikey", "key", "sig", "signature",
    };

    [GeneratedRegex(@"(?<=[?&;])(?<k>[^=&#;]+)=(?<v>[^&#;]*)")]
    private static partial Regex QueryPair();

    [GeneratedRegex(@"(?<=^|[\s,;?&""'])(?<k>[A-Za-z_]+)=(?<v>[^\s&#;,""']*)")]
    private static partial Regex TextPair();

    [GeneratedRegex(@"(?i)\b(bearer)\s+[A-Za-z0-9._~+/=-]+")]
    private static partial Regex BearerPattern();

    /// <summary>Замаскировать секретные параметры в URL (работает и для относительных адресов).</summary>
    public static string MaskUrl(string? url)
    {
        if (string.IsNullOrEmpty(url)) return url ?? "";
        return QueryPair().Replace(url, m =>
            SensitiveKeys.Contains(Uri.UnescapeDataString(m.Groups["k"].Value)) ? $"{m.Groups["k"].Value}={Mask}" : m.Value);
    }

    /// <summary>Замаскировать URL.</summary>
    public static string MaskUrl(Uri? uri) => MaskUrl(uri?.ToString());

    /// <summary>Замаскировать произвольный текст: Bearer-токены и секретные пары key=value.</summary>
    public static string MaskText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        var masked = BearerPattern().Replace(text, m => $"{m.Groups[1].Value} {Mask}");
        return TextPair().Replace(masked, m => SensitiveKeys.Contains(m.Groups["k"].Value) ? $"{m.Groups["k"].Value}={Mask}" : m.Value);
    }
}
