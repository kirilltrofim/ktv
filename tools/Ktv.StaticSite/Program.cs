// Экспорт статической демо-версии KTV: поднимает Ktv.Api в памяти с модулем demo и обходит все адреса манифеста.
//   dotnet run --project tools/Ktv.StaticSite -- <выходная папка>
// Поиск и вход в статике невозможны → выключены (KTV_ENABLE_SEARCH/KTV_ENABLE_AUTH=false).
using System.Text.Json;
using Ktv.Core.Catalog;
using Ktv.Core.Reelo;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

var output = Path.GetFullPath(args.FirstOrDefault() ?? "_site/demo");
Environment.SetEnvironmentVariable("KTV_MODULES", "demo");
Environment.SetEnvironmentVariable("KTV_ENABLE_SEARCH", "false");
Environment.SetEnvironmentVariable("KTV_ENABLE_AUTH", "false");
Environment.SetEnvironmentVariable("KTV_NAME", "KTV Demo");
Environment.SetEnvironmentVariable("KTV_KEYS", "k1:" + Convert.ToBase64String(new byte[32]));

await using var factory = new WebApplicationFactory<Ktv.Api.ApiAssemblyMarker>()
    .WithWebHostBuilder(b => b.UseSolutionRelativeContentRoot("src/Ktv.Api"));
using var http = factory.CreateClient();
var files = 0;

// KTV_PUBLIC_URL (адрес папки на хостинге) делает адреса в манифесте абсолютными; локально обходим их по пути.
var publicUrl = Environment.GetEnvironmentVariable("KTV_PUBLIC_URL")?.TrimEnd('/');

async Task<byte[]> Fetch(string path)
{
    if (publicUrl is { Length: > 0 } && path.StartsWith(publicUrl + "/", StringComparison.Ordinal)) path = path[(publicUrl.Length + 1)..];
    using var response = await http.GetAsync(path);
    var bytes = await response.Content.ReadAsByteArrayAsync();
    if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"{path} -> {(int)response.StatusCode}: {System.Text.Encoding.UTF8.GetString(bytes)}");
    var file = Path.Combine(output, path.Split('?')[0].Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    await File.WriteAllBytesAsync(file, bytes);
    files++;

    return bytes;
}

T Parse<T>(byte[] bytes) => JsonSerializer.Deserialize<T>(bytes, ReeloJson.Options)!;

var manifest = Parse<ManifestV2>(await Fetch(Routes.Manifest));
var problems = ReeloValidator.Validate(manifest).ToList();
var manifestV1 = Parse<ManifestV1>(await Fetch(Routes.ManifestV1));

// Вариант-дополнение с теми же адресами: свой пункт бокового меню и ряды на главной сразу после установки,
// без выбора в «Профиль → Источник по умолчанию».
var extension = manifest with
{
    Id = manifest.Id + ".menu",
    Name = manifest.Name + " (меню)",
    Kind = "extension",
    Capabilities = manifest.Capabilities with { Catalog = manifest.Capabilities.Catalog! with { PrimaryCandidate = false } },
};
problems.AddRange(ReeloValidator.Validate(extension));
await File.WriteAllBytesAsync(Path.Combine(output, "manifest.ext.json"), JsonSerializer.SerializeToUtf8Bytes(extension, ReeloJson.Options));
files++;
// То же дополнение в формате reeloSource: 1 (как эталонный server.mjs Reelo) — короткий адрес demo/v1.json.
var extensionV1 = manifestV1 with { Id = manifestV1.Id + ".menu1", Name = manifestV1.Name + " (v1)", Kind = "extension" };
await File.WriteAllBytesAsync(Path.Combine(output, "v1.json"), JsonSerializer.SerializeToUtf8Bytes(extensionV1, ReeloJson.Options));
files++;
await Fetch(Routes.Icon);

var itemIds = new SortedSet<string>(StringComparer.Ordinal);
var catalog = manifest.Capabilities.Catalog!;
foreach (var row in catalog.Rows ?? [])
{
    var list = Parse<ListResponse>(await Fetch(row.Items));
    problems.AddRange(ReeloValidator.Validate(list));
    foreach (var i in list.Items) itemIds.Add(i.Id);
}
foreach (var section in catalog.Sections ?? [])
{
    for (var page = 1; page <= ReeloLimits.MaxPage; page++)
    {
        var list = Parse<ListResponse>(await Fetch(section.Url.Replace("{page}", page.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        problems.AddRange(ReeloValidator.Validate(list));
        foreach (var i in list.Items) itemIds.Add(i.Id);
        if (!list.HasNext) break;
    }
    if (section.Filters is not null) problems.AddRange(ReeloValidator.Validate(Parse<FiltersResponse>(await Fetch(section.Filters))));
}
foreach (var id in itemIds)
    problems.AddRange(ReeloValidator.Validate(Parse<ItemDto>(await Fetch(catalog.Item!.Replace("{id}", id)))));

Console.WriteLine($"Экспортировано файлов: {files} → {output}");
if (problems.Count > 0)
{
    foreach (var p in problems.Distinct()) Console.Error.WriteLine("Нарушение контракта: " + p);
    return 1;
}
return 0;
