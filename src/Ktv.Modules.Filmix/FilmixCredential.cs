using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ktv.Modules.Filmix;

/// <summary>
/// Учётные данные Filmix внутри токена Reelo (ядро шифрует их AES-GCM).
/// Токен Filmix привязан к <see cref="DeviceId"/> и не ротируется — stateless-хранение подходит.
/// </summary>
/// <param name="DeviceId"><c>user_dev_id</c>.</param>
/// <param name="Token"><c>user_dev_token</c>.</param>
/// <param name="ApiBase">Базовый адрес API, на котором выдан токен.</param>
internal sealed record FilmixCredential(
    [property: JsonPropertyName("d")] string DeviceId,
    [property: JsonPropertyName("t")] string Token,
    [property: JsonPropertyName("b")] string? ApiBase)
{
    public string Serialize() => JsonSerializer.Serialize(this);

    public static FilmixCredential? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            var c = JsonSerializer.Deserialize<FilmixCredential>(json);
            return c is { DeviceId.Length: > 0, Token.Length: > 0 } ? c : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Хэш токена для ключей кэша: сам токен в ключи не кладём.</summary>
    public string CacheKey => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Token)), 0, 8);
}

/// <summary>Устройство, от имени которого идёт запрос.</summary>
/// <param name="DeviceId"><c>user_dev_id</c>.</param>
/// <param name="Token"><c>user_dev_token</c> или <c>null</c> для гостя/до входа.</param>
internal sealed record FilmixDevice(string DeviceId, string? Token)
{
    public static string NewDeviceId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
}
