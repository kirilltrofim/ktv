using System.Globalization;
using System.Text.Json;

namespace Ktv.Modules.Filmix;

/// <summary>Терпимое чтение JSON Filmix: поля бывают строкой, числом или bool в разных ответах.</summary>
internal static class FilmixJson
{
    public static JsonElement? Prop(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) ? v : null;

    public static string? Str(this JsonElement e, string name) => e.Prop(name) is { } v ? AsString(v) : null;

    public static string? AsString(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString() is { Length: > 0 } s ? s : null,
        JsonValueKind.Number => v.GetRawText(),
        JsonValueKind.True => "1",
        JsonValueKind.False => "0",
        _ => null,
    };

    public static int? Int(this JsonElement e, string name) => e.Prop(name) is { } v ? AsInt(v) : null;

    public static int? AsInt(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number when v.TryGetInt32(out var i) => i,
        JsonValueKind.Number => (int)v.GetDouble(),
        JsonValueKind.String when int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) => i,
        _ => null,
    };

    public static double? Double(this JsonElement e, string name)
    {
        if (e.Prop(name) is not { } v) return null;
        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble(),
            JsonValueKind.String when double.TryParse(v.GetString()?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
            _ => null,
        };
    }

    public static bool Bool(this JsonElement e, string name) => e.Prop(name) is { } v && v.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.Number => v.TryGetInt32(out var i) && i != 0,
        JsonValueKind.String => v.GetString() is "1" or "true" or "True",
        _ => false,
    };

    /// <summary>Список строк: массив строк, массив объектов с <c>name</c>/<c>title</c> или строка через запятую.</summary>
    public static IReadOnlyList<string> Strings(this JsonElement e, string name)
    {
        if (e.Prop(name) is not { } v) return [];
        if (v.ValueKind == JsonValueKind.String)
            return v.GetString()!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (v.ValueKind == JsonValueKind.Object)
            return v.EnumerateObject().Select(p => AsString(p.Value) ?? p.Name).Where(s => s.Length > 0).ToList();
        if (v.ValueKind != JsonValueKind.Array) return [];
        return v.EnumerateArray()
            .Select(x => x.ValueKind == JsonValueKind.Object ? x.Str("name") ?? x.Str("title") : AsString(x))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!.Trim())
            .ToList();
    }
}
