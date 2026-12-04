using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ktv.Core.Reelo;

/// <summary>Настройки JSON для ответов Reelo.</summary>
public static class ReeloJson
{
    /// <summary>camelCase, без null, кириллица без экранирования.</summary>
    public static JsonSerializerOptions Options { get; } = Create();

    /// <summary>Применить настройки к существующему экземпляру (для ASP.NET).</summary>
    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
        options.PropertyNameCaseInsensitive = true;
    }

    /// <summary>Размер ответа в байтах UTF-8.</summary>
    public static int SizeOf<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Options).Length;

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions();
        Configure(o);
        o.MakeReadOnly(populateMissingResolver: true);
        return o;
    }
}
