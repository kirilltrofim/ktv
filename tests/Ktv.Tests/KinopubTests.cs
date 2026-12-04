using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Ktv.Core.Reelo;
using Ktv.Core.Security;
using Ktv.Core.Sessions;
using Ktv.Modules.Abstractions;
using Ktv.Modules.Kinopub;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Time.Testing;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

namespace Ktv.Tests;

internal static class KinopubFixtures
{
    public static string Text(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "kinopub", "synthetic", name));

    public static JsonElement Json(string name) => JsonDocument.Parse(Text(name)).RootElement.Clone();
}

public sealed class KinopubMapperTests
{
    [Theory]
    [InlineData("Тестовый фильм / Test Movie", "Тестовый фильм", "Test Movie")]
    [InlineData("Только русское", "Только русское", null)]
    [InlineData("Same / Same", "Same", null)]
    [InlineData(" / Original", "Original", "Original")]
    public void Title_is_split(string raw, string title, string? original)
    {
        var (t, o) = KinopubMapper.SplitTitle(raw);
        Assert.Equal(title, t);
        Assert.Equal(original, o);
    }

    [Fact]
    public void Pagination()
    {
        static JsonElement P(string json) => JsonDocument.Parse(json).RootElement.Clone();
        Assert.True(KinopubMapper.HasNext(P("""{"total":3,"current":1,"perpage":25}""")));
        Assert.False(KinopubMapper.HasNext(P("""{"total":3,"current":3,"perpage":25}""")));
        Assert.True(KinopubMapper.HasNext(P("""{"total":3,"current":1,"perpage":25,"total_items":60}""")));
        Assert.False(KinopubMapper.HasNext(P("""{"total":3,"current":3,"perpage":25,"total_items":60}""")));
        Assert.False(KinopubMapper.HasNext(null));
    }

    [Fact]
    public void List_items_map_to_cards()
    {
        var page = KinopubMapper.ParsePage(KinopubFixtures.Json("items_fresh_movie.json"));
        Assert.True(page.HasNext);
        var movie = page.Items[0];
        Assert.Equal("101", movie.LocalId);
        Assert.Equal(ContentKind.Movie, movie.Kind);
        Assert.Equal("Тестовый фильм", movie.Title);
        Assert.Equal("Test Movie", movie.OriginalTitle);
        Assert.Equal("tt1234567", movie.ImdbId);
        Assert.Equal(7.1, movie.KinopoiskRating);
        Assert.Equal("https://cdn.example/p/big/101.jpg", movie.PosterUrl);
        Assert.Equal(["Актёр Один", "Актёр Два"], movie.Cast.Select(p => p.Name));
        Assert.Equal(ContentKind.Serial, page.Items[1].Kind);
    }

    [Fact]
    public void Movie_streams_prefer_hls4_and_quality_height()
    {
        var item = KinopubMapper.ParseItem(KinopubFixtures.Json("item_movie_101.json"))!;
        Assert.Equal(ContentKind.Movie, item.Kind);
        Assert.Empty(item.Seasons);
        Assert.Equal([1080, 720], item.Streams.Select(s => s.Height));
        Assert.All(item.Streams, s => Assert.Equal(StreamFormat.Hls, s.Format));
        Assert.Equal("https://cdn.example/tok/1080/hls4.m3u8", item.Streams[0].Url);
        Assert.Equal(6000, item.DurationSeconds);
    }

    [Fact]
    public void Serial_seasons_skip_episodes_without_files_and_empty_seasons()
    {
        var item = KinopubMapper.ParseItem(KinopubFixtures.Json("item_serial_202.json"))!;
        Assert.Equal(ContentKind.Serial, item.Kind);
        var season = Assert.Single(item.Seasons);
        Assert.Equal(1, season.Number);
        Assert.Equal([1, 2], season.Episodes.Select(e => e.Number));
        Assert.Equal(StreamFormat.Mp4, season.Episodes[1].Streams[0].Format);
    }
}

public sealed class SqliteSessionStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"ktv-sessions-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _path, _path + "-wal", _path + "-shm" }) if (File.Exists(f)) File.Delete(f);
    }

    [Fact]
    public async Task Stores_encrypted_values_and_honours_expiry()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-01T00:00:00Z"));
        var store = new SqliteSessionStore(_path, new Sealer(KeyRing.Parse("k1:" + Convert.ToBase64String(new byte[32]), null)), time);
        await store.SetAsync("sid", "secret-value", time.GetUtcNow().AddHours(1), default);
        Assert.Equal("secret-value", await store.GetAsync("sid", default));
        Assert.Null(await store.GetAsync("other", default));

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var raw = await File.ReadAllBytesAsync(_path);
        Assert.DoesNotContain("secret-value", System.Text.Encoding.UTF8.GetString(raw));
        Assert.DoesNotContain("sid", System.Text.Encoding.UTF8.GetString(raw).Split('\0').Where(s => s.Length == 3));

        time.Advance(TimeSpan.FromHours(2));
        Assert.Null(await store.GetAsync("sid", default));

        await store.SetAsync("sid", "v2", time.GetUtcNow().AddHours(1), default);
        await store.DeleteAsync("sid", default);
        Assert.Null(await store.GetAsync("sid", default));
    }
}

public sealed class KinopubApiTests : IDisposable
{
    private readonly ApiFactory _base = new() { Modules = "kpub" };
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _http;
    private readonly string _sessions = Path.Combine(Path.GetTempPath(), $"ktv-kpub-{Guid.NewGuid():N}.db");
    private WireMock.Server.WireMockServer Kp => _base.Filmix; // тот же WireMock-сервер, другие пути

    public KinopubApiTests()
    {
        _factory = _base.WithWebHostBuilder(b =>
        {
            b.UseSetting("KINOPUB_API", Kp.Url + "/");
            b.UseSetting("KINOPUB_CLIENT_ID", "ktv-test");
            b.UseSetting("KINOPUB_CLIENT_SECRET", "CLIENT-SECRET-XYZ");
            b.UseSetting("KINOPUB_SESSIONS", _sessions);
        });
        _http = _factory.CreateClient();
    }

    public void Dispose()
    {
        _http.Dispose();
        _factory.Dispose();
        _base.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _sessions, _sessions + "-wal", _sessions + "-shm" }) if (File.Exists(f)) File.Delete(f);
    }

    private void Stub(string path, string body, int status = 200, Func<IRequestBuilder, IRequestBuilder>? match = null, bool post = false, int priority = 10)
    {
        var request = Request.Create().WithPath(path);
        request = post ? request.UsingPost() : request.UsingGet();
        Kp.Given(match?.Invoke(request) ?? request).AtPriority(priority)
            .RespondWith(Response.Create().WithStatusCode(status).WithHeader("Content-Type", "application/json").WithBody(body));
    }

    private async Task<string> LoginAsync()
    {
        Stub("/oauth2/device", KinopubFixtures.Text("device_code.json"), post: true, match: r => r.WithParam("grant_type", "device_code").WithParam("client_secret", "CLIENT-SECRET-XYZ"));
        Stub("/oauth2/device", KinopubFixtures.Text("pending.json"), 400, post: true, match: r => r.WithParam("grant_type", "device_token").WithParam("code", "devcode-123"));
        Stub("/v1/device/notify", "{}", post: true);

        var start = (await (await _http.PostAsJsonAsync("/auth/start", new { device = new { model = "Android TV", os = "12" } })).Content.ReadFromJsonAsync<AuthStartResponse>(ReeloJson.Options))!;
        Assert.Equal("ABCDEF", start.Code);
        Assert.Equal("https://kino.pub/device", start.Url);
        Assert.Equal(5, start.Interval);

        var pending = (await (await _http.PostAsJsonAsync("/auth/poll", new { session = start.Session })).Content.ReadFromJsonAsync<AuthPollResponse>(ReeloJson.Options))!;
        Assert.Equal("pending", pending.Status);

        Stub("/oauth2/device", KinopubFixtures.Text("token_a1.json"), post: true, priority: 1, match: r => r.WithParam("grant_type", "device_token").WithParam("code", "devcode-123"));
        var authorized = (await (await _http.PostAsJsonAsync("/auth/poll", new { session = start.Session })).Content.ReadFromJsonAsync<AuthPollResponse>(ReeloJson.Options))!;
        Assert.Equal("authorized", authorized.Status);
        Assert.DoesNotContain("ACCESS-A1", authorized.Token!);
        Assert.DoesNotContain("REFRESH-R1", authorized.Token!);
        return authorized.Token!;
    }

    private HttpRequestMessage Get(string url, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    [Fact]
    public async Task Manifest_has_kinopub_sections_and_auth()
    {
        var manifest = JsonSerializer.Deserialize<ManifestV2>(await _http.GetStringAsync("/manifest.json"), ReeloJson.Options)!;
        Assert.Empty(ReeloValidator.Validate(manifest));
        Assert.NotNull(manifest.Auth);
        Assert.Contains(manifest.Capabilities.Catalog!.Sections!, s => s.Id == "kpub.movies");
        Assert.Equal(4, manifest.Capabilities.Catalog.Rows!.Count);
    }

    [Fact]
    public async Task Guest_gets_empty_lists_for_preinstall_check()
    {
        var row = await _http.SendAsync(Get("/rows/kpub.fresh-movies.json", null));
        Assert.Equal(HttpStatusCode.OK, row.StatusCode);
        var list = JsonSerializer.Deserialize<ListResponse>(await row.Content.ReadAsStringAsync(), ReeloJson.Options)!;
        Assert.Empty(list.Items);
        var page = await _http.SendAsync(Get("/catalog/kpub.movies/1.json", null));
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.DoesNotContain(Kp.LogEntries, e => e.RequestMessage!.Path.StartsWith("/v1/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Login_rows_item_and_refresh_rotation_end_to_end()
    {
        var token = await LoginAsync();

        // Ряд: A1 уже недействителен → 401 → одно обновление (R1 → A2/R2) → повтор с A2.
        Stub("/v1/items/fresh", """{"name":"Unauthorized","status":401}""", 401, match: r => r.WithParam("access_token", "ACCESS-A1"));
        Stub("/v1/items/fresh", KinopubFixtures.Text("items_fresh_movie.json"), match: r => r.WithParam("access_token", "ACCESS-A2").WithParam("type", "movie"));
        Stub("/oauth2/token", KinopubFixtures.Text("token_a2.json"), post: true, match: r => r.WithParam("grant_type", "refresh_token").WithParam("refresh_token", "REFRESH-R1"));

        var rowResponse = await _http.SendAsync(Get("/rows/kpub.fresh-movies.json", token));
        Assert.Equal(HttpStatusCode.OK, rowResponse.StatusCode);
        Assert.Equal("no-store", rowResponse.Headers.CacheControl?.ToString());
        var row = JsonSerializer.Deserialize<ListResponse>(await rowResponse.Content.ReadAsStringAsync(), ReeloJson.Options)!;
        Assert.Empty(ReeloValidator.Validate(row));
        Assert.Equal(["kpub.101", "kpub.202"], row.Items.Select(i => i.Id));

        // Второй запрос идёт сразу с A2 из хранилища, без нового обновления.
        Assert.Equal(HttpStatusCode.OK, (await _http.SendAsync(Get("/rows/kpub.fresh-movies.json", token))).StatusCode);
        Assert.Single(Kp.LogEntries, e => e.RequestMessage!.Path == "/oauth2/token");

        // Карточка фильма с файлами и сериал.
        Stub("/v1/items/101", KinopubFixtures.Text("item_movie_101.json"), match: r => r.WithParam("access_token", "ACCESS-A2"));
        var movie = JsonSerializer.Deserialize<ItemDto>(await (await _http.SendAsync(Get("/item/kpub.101.json", token))).Content.ReadAsStringAsync(), ReeloJson.Options)!;
        Assert.Empty(ReeloValidator.Validate(movie));
        Assert.Equal(2, movie.Streams!.Count);

        Stub("/v1/items/202", KinopubFixtures.Text("item_serial_202.json"), match: r => r.WithParam("access_token", "ACCESS-A2"));
        var serial = JsonSerializer.Deserialize<ItemDto>(await (await _http.SendAsync(Get("/item/kpub.202.json", token))).Content.ReadAsStringAsync(), ReeloJson.Options)!;
        Assert.Empty(ReeloValidator.Validate(serial));
        Assert.Single(serial.Seasons!);

        // Фильм без файлов в карточке → media-links.
        Stub("/v1/items/103", KinopubFixtures.Text("item_movie_103_nolinks.json"));
        Stub("/v1/items/media-links", KinopubFixtures.Text("media_links_9300.json"), match: r => r.WithParam("mid", "9300"));
        var nolinks = JsonSerializer.Deserialize<ItemDto>(await (await _http.SendAsync(Get("/item/kpub.103.json", token))).Content.ReadAsStringAsync(), ReeloJson.Options)!;
        Assert.Equal("https://cdn.example/tok/x/hls4.m3u8", Assert.Single(nolinks.Streams!).Url);

        // В логах нет ни одного секрета Kinopub.
        var logs = string.Join('\n', _base.Logs.Messages);
        Assert.Contains("access_token=***", logs);
        foreach (var secret in new[] { "ACCESS-A1", "ACCESS-A2", "REFRESH-R1", "REFRESH-R2", "CLIENT-SECRET-XYZ", "devcode-123", token })
            Assert.DoesNotContain(secret, logs);
    }

    [Fact]
    public async Task Rejected_refresh_means_relogin()
    {
        var token = await LoginAsync();
        Stub("/v1/items", """{"status":401}""", 401);
        Stub("/oauth2/token", """{"error":"invalid_grant"}""", 400, post: true);

        var response = await _http.SendAsync(Get("/catalog/kpub.movies/1.json", token));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        // Сессия удалена: следующий запрос не пытается обновляться снова.
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.SendAsync(Get("/catalog/kpub.movies/1.json", token))).StatusCode);
        Assert.Single(Kp.LogEntries, e => e.RequestMessage!.Path == "/oauth2/token");
    }
}
