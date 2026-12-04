using Ktv.Core.Reelo;
using Ktv.Modules.Abstractions;
using Ktv.Modules.Filmix;

namespace Ktv.Tests;

/// <summary>Маппинг post → item на синтетических фикстурах (формат из открытых клиентов).</summary>
public class FilmixMapperTests
{
    [Fact]
    public void Movie_streams_are_voice_by_quality_within_cap()
    {
        var details = FilmixMapper.ParsePost(Fixtures.Json("post_movie_101.json"), "101", qualityCap: 1080, qualitiesPerVoice: 2, livehash: "NEWHASH")!;
        Assert.Equal(ContentKind.Movie, details.Kind);
        Assert.Equal("The Matrix", details.OriginalTitle);
        Assert.Equal(8.5, details.KinopoiskRating);
        Assert.Equal("Хакер Нео узнаёт «правду» о мире.", details.Description);
        Assert.Equal(["Фантастика", "Боевик"], details.Genres);

        var s = details.Streams;
        Assert.Equal(["Дубляж", "Дубляж", "Оригинал", "Оригинал", "Только 4K"], s.Select(x => x.Audio!.Label));
        Assert.Equal([1080, 720, 1080, 720, 2160], s.Select(x => x.Height!.Value));  // 4K без вариантов ниже потолка → самое низкое, что есть
        Assert.All(s, x => Assert.Contains("/s/NEWHASH/", x.Url));
        Assert.Equal("https://nl201.cdn.filmix.example/s/NEWHASH/f/101_1080.mp4", s[0].Url);
        Assert.Equal("https://nl201.cdn.filmix.example/s/NEWHASH/f/101o_720.mp4", s[3].Url);

        var item = ReeloMapper.ToItem(FilmixModule.ModuleKey, details);
        Assert.Equal("fmx.101", item.Id);
        Assert.Empty(ReeloValidator.Validate(item));
    }

    [Theory]
    [InlineData(480, 480)]
    [InlineData(720, 720)]
    [InlineData(2160, 2160)]
    public void Quality_cap_by_tier(int cap, int expectedTop)
    {
        var details = FilmixMapper.ParsePost(Fixtures.Json("post_movie_101.json"), "101", cap, 1, null)!;
        Assert.Equal(expectedTop, details.Streams.First(s => s.Audio!.Label == "Оригинал").Height);
    }

    [Fact]
    public void Tier_from_profile()
    {
        Assert.Equal(1080, FilmixMapper.QualityCap(Fixtures.Json("user_profile_pro.json")));
        Assert.Equal(480, FilmixMapper.QualityCap(null));
        Assert.Equal(480, FilmixMapper.QualityCap(Fixtures.Json("user_profile_pending.json")));
    }

    [Fact]
    public void Many_voices_fit_into_16_streams()
    {
        var voices = Enumerable.Range(1, 20).Select(i => ($"Озвучка {i}", (string?)$"https://cdn/s/H/f/x{i}_[1080,720,480].mp4", (System.Text.Json.JsonElement?)null));
        var streams = FilmixMapper.SelectStreams(voices, 1080, 2, null);
        Assert.Equal(16, streams.Count);
        Assert.All(streams, s => Assert.Equal(1080, s.Height));
        Assert.Equal(16, streams.Select(s => s.Audio!.Id).Distinct().Count());
    }

    [Fact]
    public void Serial_playlist_is_pivoted_to_episodes_with_voices()
    {
        var details = FilmixMapper.ParsePost(Fixtures.Json("post_serial_202.json"), "202", 1080, 2, "NEWHASH")!;
        Assert.Equal(ContentKind.Serial, details.Kind);
        Assert.Equal([1, 2], details.Seasons.Select(s => s.Number));
        var s1 = details.Seasons[0];
        Assert.Equal([1, 2, 3], s1.Episodes.Select(e => e.Number));
        var e1 = s1.Episodes[0];
        Assert.Equal(["Дубляж", "Дубляж", "LostFilm", "LostFilm"], e1.Streams.Select(x => x.Audio!.Label));
        Assert.Equal([1080, 720, 720, 480], e1.Streams.Select(x => x.Height!.Value));
        Assert.Equal(["LostFilm", "LostFilm"], s1.Episodes[2].Streams.Select(x => x.Audio!.Label));

        var item = ReeloMapper.ToItem(FilmixModule.ModuleKey, details);
        Assert.Equal("serial", item.Type);
        Assert.Null(item.Streams);
        Assert.Empty(ReeloValidator.Validate(item));
    }

    [Fact]
    public void Cards_from_catalog_and_search()
    {
        var cards = FilmixMapper.ParseCards(Fixtures.Json("catalog_s0.json"), ContentKind.Movie);
        Assert.Equal(["101", "102", "103"], cards.Select(c => c.LocalId));
        Assert.Equal("https://thumbs.filmix.example/posters/101.jpg", cards[0].PosterUrl);
        Assert.Equal("https://thumbs.filmix.example/posters/102.jpg", cards[1].PosterUrl);
        Assert.Equal(2010, cards[1].Year);

        var found = FilmixMapper.ParseCards(Fixtures.Json("search.json"), null);
        Assert.Equal(1999, found[0].Year); // из alt_name
        Assert.Equal(ContentKind.Movie, found[0].Kind);
        Assert.Equal(ContentKind.Serial, found[1].Kind);
    }

    [Fact]
    public void Livehash_extraction_and_replacement()
    {
        Assert.Equal("NEWHASH", FilmixMapper.ExtractLivehash(Fixtures.Json("post_livehash_171042.json")));
        Assert.Equal("https://c/s/NEW/f/1.mp4", FilmixMapper.ReplaceLivehash("https://c/s/OLD/f/1.mp4", "NEW"));
        Assert.Equal("https://c/s/OLD/f/1.mp4", FilmixMapper.ReplaceLivehash("https://c/s/OLD/f/1.mp4", null));
    }
}

/// <summary>Реальные снимки зонда: если есть — маппинг обязан давать валидный для Reelo результат.</summary>
public class RealFixtureTests
{
    [Fact]
    public void Real_posts_map_to_valid_items()
    {
        var files = Fixtures.Real("post_").ToList();
        if (files.Count == 0) Assert.Skip("Реальные фикстуры ещё не сняты: dotnet run --project tools/FilmixProbe");
        foreach (var file in files)
        {
            var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file)).RootElement;
            var id = json.GetProperty("id").ToString();
            var details = FilmixMapper.ParsePost(json, id, 1080, 2, null);
            Assert.NotNull(details);
            var item = ReeloMapper.ToItem("fmx", details!);
            Assert.True(item.Streams is { Count: > 0 } || item.Seasons is { Count: > 0 }, $"{Path.GetFileName(file)}: нет потоков");
            Assert.Empty(ReeloValidator.Validate(item));
        }
    }

    [Fact]
    public void Real_catalogs_map_to_valid_lists()
    {
        var files = Fixtures.Real("catalog_").Concat(Fixtures.Real("search")).ToList();
        if (files.Count == 0) Assert.Skip("Реальные фикстуры ещё не сняты: dotnet run --project tools/FilmixProbe");
        foreach (var file in files)
        {
            var cards = FilmixMapper.ParseCards(System.Text.Json.JsonDocument.Parse(File.ReadAllText(file)).RootElement, null);
            Assert.NotEmpty(cards);
            Assert.Empty(ReeloValidator.Validate(ReeloMapper.ToList("fmx", new ContentPage(cards, true))));
        }
    }
}
