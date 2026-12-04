using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Ktv.Core.Reelo;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace Ktv.Tests;

public sealed class ApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _http;

    public ApiTests()
    {
        _http = _factory.CreateClient();
        Stub("check_update", Fixtures.Text("check_update.json"));
    }

    public void Dispose()
    {
        _http.Dispose();
        _factory.Dispose();
    }

    private void Stub(string method, string body, int status = 200, Func<IRequestBuilder, IRequestBuilder>? match = null, int priority = 10)
    {
        var request = Request.Create().WithPath("/api/v2/" + method).UsingGet();
        _factory.Filmix.Given(match?.Invoke(request) ?? request).AtPriority(priority)
            .RespondWith(Response.Create().WithStatusCode(status).WithHeader("Content-Type", "application/json").WithBody(body));
    }

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, ReeloJson.Options)!;

    [Fact]
    public async Task Manifest_is_valid_against_schema_and_rules()
    {
        var response = await _http.GetAsync("/manifest.json");
        response.EnsureSuccessStatusCode();
        Assert.Equal("*", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(text.Length < ReeloLimits.ManifestBytes);

        var schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "spec", "reelo-plugin-v2.schema.json")));
        var result = schema.Evaluate(JsonDocument.Parse(text).RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        Assert.True(result.IsValid, JsonSerializer.Serialize(result));

        var manifest = Read<ManifestV2>(text);
        Assert.Empty(ReeloValidator.Validate(manifest));
        Assert.Equal("ktv", manifest.Id);
        Assert.Equal("KTV", manifest.Name);
        var catalog = manifest.Capabilities.Catalog!;
        Assert.True(catalog.PrimaryCandidate);
        Assert.True(catalog.FreshStreams);
        Assert.Equal(["fmx.movies", "fmx.series", "fmx.cartoons", "fmx.cartoon-series"], catalog.Sections!.Select(s => s.Id));
        Assert.All(catalog.Sections!, s => Assert.Contains("{page}", s.Url));
        Assert.NotNull(manifest.Auth);
    }

    [Fact]
    public async Task Manifest_v1_fallback()
    {
        var json = JsonNode.Parse(await _http.GetStringAsync("/manifest.v1.json"))!;
        Assert.Equal(1, (int)json["reeloSource"]!);
        Assert.Equal("content-source", (string)json["kind"]!);
        Assert.Equal(4, json["catalog"]!.AsArray().Count);
    }

    [Fact]
    public async Task Options_preflight_is_204_with_cors()
    {
        var response = await _http.SendAsync(new HttpRequestMessage(HttpMethod.Options, "/auth/poll"));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("*", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Contains("Authorization", response.Headers.GetValues("Access-Control-Allow-Headers").Single());
        Assert.Contains("Content-Type", response.Headers.GetValues("Access-Control-Allow-Headers").Single());
    }

    [Fact]
    public async Task Row_works_as_guest()
    {
        Stub("catalog", Fixtures.Text("catalog_s0.json"));
        var response = await _http.GetAsync("/rows/fmx.new-movies.json");
        response.EnsureSuccessStatusCode();
        var list = Read<ListResponse>(await response.Content.ReadAsStringAsync());
        Assert.Equal(["fmx.101", "fmx.102", "fmx.103"], list.Items.Select(i => i.Id));
        Assert.False(list.HasNext);
        Assert.All(list.Items, i => Assert.True(i.DetailsPending));
        Assert.Empty(ReeloValidator.Validate(list));
        Assert.Contains("public", response.Headers.CacheControl!.ToString());

        var call = _factory.Filmix.LogEntries.Last(e => e.RequestMessage!.Path!.EndsWith("/catalog")).RequestMessage!;
        Assert.Equal("s0", call.Query!["filter"]!.Single());
        Assert.Equal("date", call.Query!["orderby"]!.Single());
        Assert.NotEmpty(call.Query!["user_dev_id"]!.Single());
    }

    [Fact]
    public async Task Section_applies_sort_filter_and_rejects_unknown_values()
    {
        Stub("catalog", Fixtures.Text("catalog_s0.json"));
        var list = Read<ListResponse>(await _http.GetStringAsync("/catalog/fmx.series/2.json?sort=rating"));
        Assert.True(list.HasNext);
        var call = _factory.Filmix.LogEntries.Last(e => e.RequestMessage!.Path!.EndsWith("/catalog")).RequestMessage!;
        Assert.Equal("s7", call.Query!["filter"]!.Single());
        Assert.Equal("rating", call.Query!["orderby"]!.Single());
        Assert.Equal("2", call.Query!["page"]!.Single());

        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GetAsync("/catalog/fmx.series/1.json?sort=views-")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GetAsync("/catalog/fmx.series/101.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/catalog/fmx.nope/1.json")).StatusCode);

        var filters = Read<FiltersResponse>(await _http.GetStringAsync("/catalog/fmx.series/filters.json"));
        Assert.Equal("sort", Assert.Single(filters.Filters).Key);
        Assert.Empty(ReeloValidator.Validate(filters));
    }

    [Fact]
    public async Task Search_handles_cyrillic_and_empty()
    {
        Stub("search", Fixtures.Text("search.json"));
        var list = Read<ListResponse>(await _http.GetStringAsync("/search.json?q=" + Uri.EscapeDataString("матрица") + "&page=1"));
        Assert.Equal(["fmx.101", "fmx.202"], list.Items.Select(i => i.Id));
        Assert.Equal("serial", list.Items[1].Type);
        var call = _factory.Filmix.LogEntries.Last(e => e.RequestMessage!.Path!.EndsWith("/search")).RequestMessage!;
        Assert.Equal("матрица", call.Query!["story"]!.Single());

        var empty = Read<ListResponse>(await _http.GetStringAsync("/search.json?q=&page=1"));
        Assert.Empty(empty.Items);
    }

    [Fact]
    public async Task Item_movie_and_serial()
    {
        Stub("post/101", Fixtures.Text("post_movie_101.json"));
        Stub("post/202", Fixtures.Text("post_serial_202.json"));
        Stub("post/171042", Fixtures.Text("post_livehash_171042.json"));

        var response = await _http.GetAsync("/item/fmx.101.json");
        response.EnsureSuccessStatusCode();
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        var movie = Read<ItemDto>(await response.Content.ReadAsStringAsync());
        Assert.Equal("fmx.101", movie.Id);
        Assert.All(movie.Streams!, s => Assert.True(s.Height <= 480 || s.Audio!.Label == "Только 4K")); // гость: потолок 480
        Assert.All(movie.Streams!, s => Assert.Contains("/s/NEWHASH/", s.Url));
        Assert.Empty(ReeloValidator.Validate(movie));

        var serial = Read<ItemDto>(await _http.GetStringAsync("/item/fmx.202.json"));
        Assert.Equal("serial", serial.Type);
        Assert.Empty(ReeloValidator.Validate(serial));

        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/item/fmx.abc.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.GetAsync("/item/zzz.1.json")).StatusCode);
    }

    [Fact]
    public async Task Upstream_failure_is_502_not_empty_list()
    {
        Stub("catalog", "{\"error\":{\"code\":500,\"message\":\"boom\"}}");
        var response = await _http.GetAsync("/rows/fmx.popular-series.json");
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Device_code_login_end_to_end_and_tokens_never_logged()
    {
        const string filmixToken = "synthetic-device-token-0001";
        Stub("token_request", Fixtures.Text("token_request.json"));
        Stub("user_profile", Fixtures.Text("user_profile_pending.json"));

        var start = await (await _http.PostAsJsonAsync("/auth/start", new { device = new { model = "LG OLED55C1", platform = "webos", os = "7.6.0" } }))
            .Content.ReadFromJsonAsync<AuthStartResponse>(ReeloJson.Options);
        Assert.NotNull(start);
        Assert.Equal("K7Q2X9", start.Code);
        Assert.Equal("https://filmix.example/consoles", start.Url);
        Assert.Empty(ReeloValidator.Validate(start));
        Assert.DoesNotContain(filmixToken, start.Session); // session зашифрован

        var pending = await Poll(start.Session);
        Assert.Equal("pending", pending.Status);

        Stub("user_profile", Fixtures.Text("user_profile_pro.json"), priority: 1);
        var authorized = await Poll(start.Session);
        Assert.Equal("authorized", authorized.Status);
        Assert.NotNull(authorized.Token);
        Assert.True(authorized.Token!.Length <= ReeloLimits.TokenLength);
        Assert.DoesNotContain(filmixToken, authorized.Token);

        // С токеном: потолок качества Pro = 1080, ответ не кэшируется.
        Stub("post/101", Fixtures.Text("post_movie_101.json"));
        Stub("post/171042", Fixtures.Text("post_livehash_171042.json"));
        var request = new HttpRequestMessage(HttpMethod.Get, "/item/fmx.101.json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authorized.Token);
        var response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        var item = Read<ItemDto>(await response.Content.ReadAsStringAsync());
        Assert.Contains(item.Streams!, s => s.Height == 1080);
        var call = _factory.Filmix.LogEntries.Last(e => e.RequestMessage!.Path!.EndsWith("/post/101")).RequestMessage!;
        Assert.Equal(filmixToken, call.Query!["user_dev_token"]!.Single());

        // Токен Filmix и токен Reelo не попадают в логи.
        Assert.NotEmpty(_factory.Logs.Messages);
        Assert.Contains(_factory.Logs.Messages, m => m.Contains("user_dev_token=***"));
        Assert.DoesNotContain(_factory.Logs.Messages, m => m.Contains(filmixToken));
        Assert.DoesNotContain(_factory.Logs.Messages, m => m.Contains(authorized.Token!));

        // Просроченный/мусорный session → expired, мусорный токен → 401.
        Assert.Equal("expired", (await Poll("garbage")).Status);
        var bad = new HttpRequestMessage(HttpMethod.Get, "/rows/fmx.new-movies.json");
        bad.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authorized.Token[..^4] + "AAAA");
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.SendAsync(bad)).StatusCode);
    }

    [Fact]
    public async Task Revoked_filmix_device_is_401()
    {
        Stub("token_request", Fixtures.Text("token_request.json"));
        Stub("user_profile", Fixtures.Text("user_profile_pro.json"));
        var start = await (await _http.PostAsJsonAsync("/auth/start", new { })).Content.ReadFromJsonAsync<AuthStartResponse>(ReeloJson.Options);
        var token = (await Poll(start!.Session)).Token!;

        Stub("post/101", "{}", status: 403);
        var request = new HttpRequestMessage(HttpMethod.Get, "/item/fmx.101.json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.SendAsync(request)).StatusCode);
    }

    private async Task<AuthPollResponse> Poll(string session) =>
        (await (await _http.PostAsJsonAsync("/auth/poll", new { session })).Content.ReadFromJsonAsync<AuthPollResponse>(ReeloJson.Options))!;
}

public sealed class DemoModuleTests : IDisposable
{
    private readonly ApiFactory _factory = new() { Modules = "demo" };

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Demo_catalog_is_fully_valid()
    {
        using var http = _factory.CreateClient();
        var manifest = JsonSerializer.Deserialize<ManifestV2>(await http.GetStringAsync("/manifest.json"), ReeloJson.Options)!;
        Assert.Empty(ReeloValidator.Validate(manifest));
        Assert.Null(manifest.Auth); // у демо нет входа
        var catalog = manifest.Capabilities.Catalog!;
        foreach (var section in catalog.Sections!)
        {
            var page = 1;
            ListResponse list;
            do
            {
                list = JsonSerializer.Deserialize<ListResponse>(await http.GetStringAsync("/" + section.Url.Replace("{page}", page++.ToString())), ReeloJson.Options)!;
                Assert.Empty(ReeloValidator.Validate(list));
                foreach (var i in list.Items.Take(3))
                    Assert.Empty(ReeloValidator.Validate(JsonSerializer.Deserialize<ItemDto>(await http.GetStringAsync("/item/" + i.Id + ".json"), ReeloJson.Options)!));
            } while (list.HasNext);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsJsonAsync("/auth/start", new { })).StatusCode);
    }

    [Fact]
    public async Task Primary_false_makes_plugin_an_extension()
    {
        using var factory = _factory.WithWebHostBuilder(b => b.UseSetting("PRIMARY", "false"));
        using var http = factory.CreateClient();
        var v2 = JsonSerializer.Deserialize<ManifestV2>(await http.GetStringAsync("/manifest.json"), ReeloJson.Options)!;
        Assert.False(v2.Capabilities.Catalog!.PrimaryCandidate);
        Assert.Equal("extension", v2.Kind);
        Assert.NotEmpty(v2.Capabilities.Catalog.Sections!);
        Assert.Empty(ReeloValidator.Validate(v2));
        using var v1 = JsonDocument.Parse(await http.GetStringAsync("/manifest.v1.json"));
        Assert.Equal("extension", v1.RootElement.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task Primary_is_default()
    {
        using var http = _factory.CreateClient();
        var v2 = JsonSerializer.Deserialize<ManifestV2>(await http.GetStringAsync("/manifest.json"), ReeloJson.Options)!;
        Assert.True(v2.Capabilities.Catalog!.PrimaryCandidate);
        Assert.Equal("content-source", v2.Kind);
    }
}
