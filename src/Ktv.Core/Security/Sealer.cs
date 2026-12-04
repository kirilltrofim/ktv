using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Ktv.Core.Security;

/// <summary>
/// Шифрование непрозрачных строк (токен Reelo, session входа) AES-256-GCM.
/// Формат: <c>{kid}.{base64url(nonce[12] | ciphertext | tag[16])}</c>. Назначение (purpose) идёт в AAD:
/// session нельзя подсунуть вместо токена и наоборот.
/// </summary>
public sealed class Sealer(KeyRing keys)
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    /// <summary>Зашифровать.</summary>
    public string Seal(string purpose, string plaintext)
    {
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var buffer = new byte[NonceSize + plain.Length + TagSize];
        var nonce = buffer.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using (var aes = new AesGcm(keys.Active, TagSize))
            aes.Encrypt(nonce, plain, buffer.AsSpan(NonceSize, plain.Length), buffer.AsSpan(NonceSize + plain.Length), Aad(purpose, keys.ActiveKid));
        return $"{keys.ActiveKid}.{Base64Url.EncodeToString(buffer)}";
    }

    /// <summary>Расшифровать. <c>null</c> — подделка, чужое назначение, неизвестный ключ или мусор.</summary>
    public string? Unseal(string purpose, string? sealedValue)
    {
        if (string.IsNullOrEmpty(sealedValue)) return null;
        var dot = sealedValue.IndexOf('.');
        if (dot <= 0) return null;
        var kid = sealedValue[..dot];
        if (!keys.TryGet(kid, out var key)) return null;
        byte[] buffer;
        try { buffer = Base64Url.DecodeFromChars(sealedValue.AsSpan(dot + 1)); }
        catch (FormatException) { return null; }
        if (buffer.Length < NonceSize + TagSize) return null;
        var cipherLength = buffer.Length - NonceSize - TagSize;
        var plain = new byte[cipherLength];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(buffer.AsSpan(0, NonceSize), buffer.AsSpan(NonceSize, cipherLength), buffer.AsSpan(NonceSize + cipherLength), plain, Aad(purpose, kid));
        }
        catch (AuthenticationTagMismatchException) { return null; }
        return Encoding.UTF8.GetString(plain);
    }

    private static byte[] Aad(string purpose, string kid) => Encoding.UTF8.GetBytes($"ktv|{purpose}|{kid}");
}
