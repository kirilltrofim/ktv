// Зонд Filmix. Запуск (из корня репозитория, с машины, откуда Filmix доступен):
//   dotnet run --project tools/FilmixProbe -- [--host https://filmixapp.cyou/api/v2/] [--site https://filmix.my]
//                                             [--out tests/fixtures/filmix] [--query матрица] [--movie ID] [--serial ID] [--guest]
// Сессия (devId + токен) хранится в .probe-session.json (в .gitignore) — повторный запуск не требует входа.
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ktv.Modules.Filmix;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var opts = Args.Parse(args);
var services = new ServiceCollection()
    .AddLogging(b => b.AddSimpleConsole(o => o.SingleLine = true).SetMinimumLevel(LogLevel.Information))
    .AddFilmixModule(o =>
    {
        if (opts.Host is not null) o.Hosts = [opts.Host];
        if (opts.Site is not null) o.Site = opts.Site;
        o.RequestTimeout = TimeSpan.FromSeconds(20);
    });
await using var sp = services.BuildServiceProvider();
var api = sp.GetRequiredService<FilmixApi>();
var ct = CancellationToken.None;
Directory.CreateDirectory(opts.Out);
var secrets = new HashSet<string>();

Console.WriteLine("1. Поиск рабочего зеркала (check_update)…");
var host = await api.ResolveHostAsync(ct);
Console.WriteLine($"   зеркало: {host}");
var guest = new FilmixDevice(api.GuestDeviceId, null);
await Dump("check_update", "check_update", [], guest);

FilmixDevice device;
if (opts.Guest)
{
    device = guest;
    Console.WriteLine("2. Режим гостя (--guest): вход пропущен.");
}
else if (File.Exists(Args.SessionFile) && FilmixCredential.Parse(await File.ReadAllTextAsync(Args.SessionFile)) is { } saved)
{
    device = new FilmixDevice(saved.DeviceId, saved.Token);
    secrets.Add(saved.Token);
    Console.WriteLine($"2. Сессия из {Args.SessionFile} (удалите файл, чтобы войти заново).");
}
else
{
    Console.WriteLine("2. Вход по коду (token_request)…");
    var devId = FilmixDevice.NewDeviceId();
    var tr = await api.GetAsync("token_request", [], new FilmixDevice(devId, null), host, ct);
    var token = tr.Str("user_dev_token") ?? tr.Str("code") ?? throw new InvalidOperationException("token_request без токена: " + tr);
    var userCode = tr.Str("user_code") ?? throw new InvalidOperationException("token_request без user_code");
    secrets.Add(token);
    await Save("token_request", tr);
    var site = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<FilmixOptions>>().Value.Site.TrimEnd('/');
    Console.WriteLine();
    Console.WriteLine($"   Откройте {site}/consoles → «Активировать новое устройство» и введите код:  {userCode}");
    Console.WriteLine("   Жду активации (до 15 минут)…");
    device = new FilmixDevice(devId, token);
    var deadline = DateTime.UtcNow.AddMinutes(15);
    while (true)
    {
        if (DateTime.UtcNow > deadline) throw new TimeoutException("Код не активирован за 15 минут.");
        await Task.Delay(TimeSpan.FromSeconds(5));
        try
        {
            var profile = await api.GetAsync("user_profile", [], device, host, ct);
            var user = profile.Prop("user_data") ?? profile;
            if (user.Str("login") is not null) break;
        }
        catch (Exception ex) { Console.WriteLine($"   …ещё нет ({ex.GetType().Name})"); }
    }
    await File.WriteAllTextAsync(Args.SessionFile, new FilmixCredential(devId, token, host).Serialize());
    Console.WriteLine($"   Готово. Сессия сохранена в {Args.SessionFile}.");
}

Console.WriteLine("3. Съём ответов…");
var profileJson = await Dump("user_profile", "user_profile", [], device);
Console.WriteLine($"   потолок качества по тарифу: {FilmixMapper.QualityCap(profileJson)}p");
var movies = await Dump("catalog_s0_date_p1", "catalog", Catalog("s0", "date", 1), device);
await Dump("catalog_s0_date_p2", "catalog", Catalog("s0", "date", 2), device);
await Dump("catalog_s0_rating_p1", "catalog", Catalog("s0", "rating", 1), device);
var serials = await Dump("catalog_s7_date_p1", "catalog", Catalog("s7", "date", 1), device);
await Dump("catalog_s14_date_p1", "catalog", Catalog("s14", "date", 1), device);
await Dump("catalog_s93_date_p1", "catalog", Catalog("s93", "date", 1), device);
await Dump("search", "search", [new("story", opts.Query), new("page", "1")], device);
await Dump("search_p2", "search", [new("story", opts.Query), new("page", "2")], device);

var movieId = opts.Movie ?? FirstId(movies);
var serialId = opts.Serial ?? FirstId(serials);
if (movieId is not null) await Dump($"post_movie_{movieId}", $"post/{movieId}", [], device);
if (serialId is not null) await Dump($"post_serial_{serialId}", $"post/{serialId}", [], device);
await Dump($"post_livehash_{FilmixModule.LivehashPostId}", $"post/{FilmixModule.LivehashPostId}", [], device);

Console.WriteLine();
Console.WriteLine($"Готово: {Path.GetFullPath(opts.Out)}. Проверьте, что в файлах нет личных данных, и закоммитьте.");
return 0;

async Task<System.Text.Json.JsonElement> Dump(string name, string method, KeyValuePair<string, string?>[] query, FilmixDevice dev)
{
    try
    {
        var json = await api.GetAsync(method, query, dev, host, ct);
        await Save(name, json);
        Console.WriteLine($"   ✓ {name}");
        return json;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"   ✗ {name}: {ex.GetType().Name}: {ex.Message}");
        await File.WriteAllTextAsync(Path.Combine(opts.Out, name + ".error.txt"), $"{ex.GetType().Name}: {ex.Message}");
        return default;
    }
}

async Task Save(string name, System.Text.Json.JsonElement json)
{
    var node = JsonNode.Parse(json.GetRawText());
    Masker.Mask(node, secrets);
    var text = node?.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) ?? "null";
    foreach (var s in secrets.Where(s => s.Length >= 6)) text = text.Replace(s, Masker.Mask_);
    await File.WriteAllTextAsync(Path.Combine(opts.Out, name + ".json"), text);
}

static KeyValuePair<string, string?>[] Catalog(string filter, string orderBy, int page) =>
    [new("page", page.ToString()), new("filter", filter), new("orderby", orderBy), new("orderdir", "desc")];

static string? FirstId(System.Text.Json.JsonElement root) =>
    root.ValueKind == System.Text.Json.JsonValueKind.Undefined ? null
    : FilmixMapper.ParseCards(root, null).FirstOrDefault()?.LocalId;

internal sealed record Args(string? Host, string? Site, string Out, string Query, string? Movie, string? Serial, bool Guest)
{
    public const string SessionFile = ".probe-session.json";

    public static Args Parse(string[] a)
    {
        string? Get(string name) => Array.IndexOf(a, name) is var i and >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        return new Args(Get("--host"), Get("--site"), Get("--out") ?? "tests/fixtures/filmix", Get("--query") ?? "матрица",
            Get("--movie"), Get("--serial"), a.Contains("--guest"));
    }
}

/// <summary>Маскирование личных данных в снимках: токены, логин, почта, аватар.</summary>
internal static class Masker
{
    public const string Mask_ = "***";
    private static readonly HashSet<string> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        "user_dev_token", "token", "code", "user_code", "login", "email", "mail", "phone", "avatar", "user_id", "pro_date", "ip",
    };

    public static void Mask(JsonNode? node, HashSet<string> secrets)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var key in o.Select(p => p.Key).ToList())
                {
                    if (Keys.Contains(key) && o[key] is JsonValue) o[key] = Mask_;
                    else Mask(o[key], secrets);
                }
                break;
            case JsonArray arr:
                foreach (var item in arr) Mask(item, secrets);
                break;
        }
    }
}
