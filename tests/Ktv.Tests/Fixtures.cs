using System.Text.Json;

namespace Ktv.Tests;

internal static class Fixtures
{
    public static string Dir => Path.Combine(AppContext.BaseDirectory, "fixtures", "filmix");

    public static string Text(string name) => File.ReadAllText(Path.Combine(Dir, "synthetic", name));

    public static JsonElement Json(string name) => JsonDocument.Parse(Text(name)).RootElement.Clone();

    /// <summary>Реальные снимки зонда (если сняты).</summary>
    public static IEnumerable<string> Real(string prefix) =>
        Directory.Exists(Dir) ? Directory.EnumerateFiles(Dir, prefix + "*.json", SearchOption.TopDirectoryOnly) : [];
}
