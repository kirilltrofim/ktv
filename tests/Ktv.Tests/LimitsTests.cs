using Ktv.Core.Reelo;
using Ktv.Modules.Abstractions;

namespace Ktv.Tests;

/// <summary>Лимиты Reelo: маппер обрезает лишнее, валидатор ловит нарушения.</summary>
public class LimitsTests
{
    private static MediaStream S(string url, int h) => new(url, StreamFormat.Mp4, h);

    private static ContentDetails Movie(IEnumerable<MediaStream> streams) => new()
    {
        LocalId = "1",
        Kind = ContentKind.Movie,
        Title = "Фильм",
        Streams = streams.ToList(),
    };

    [Fact]
    public void Streams_are_capped_at_16_with_https_first()
    {
        var streams = Enumerable.Range(0, 30).Select(i => S(i % 2 == 0 ? $"http://cdn/{i}.mp4" : $"https://cdn/{i}.mp4", 720));
        var item = ReeloMapper.ToItem("fmx", Movie(streams));
        Assert.Equal(16, item.Streams!.Count);
        Assert.All(item.Streams.Take(15), s => Assert.StartsWith("https://", s.Url));
        Assert.Empty(ReeloValidator.Validate(item));
    }

    [Fact]
    public void Invalid_streams_are_dropped()
    {
        var item = ReeloMapper.ToItem("fmx", Movie([S("ftp://x/1.mp4", 720), S("not a url", 720), S("https://ok/1.mp4", 99999)]));
        var s = Assert.Single(item.Streams!);
        Assert.Null(s.Height); // вне 144..4320
    }

    [Fact]
    public void Seasons_and_episodes_are_capped()
    {
        var seasons = Enumerable.Range(1, 70).Select(n => new Season(n, $"Сезон {n}",
            Enumerable.Range(1, 10).Select(e => new Episode(e, null, e == 5 ? [] : [S($"https://cdn/{n}/{e}.mp4", 720)])).ToList()));
        var item = ReeloMapper.ToItem("fmx", new ContentDetails { LocalId = "2", Kind = ContentKind.Serial, Title = "С", Seasons = seasons.ToList() });
        Assert.Equal("serial", item.Type);
        Assert.True(item.Seasons!.Count <= ReeloLimits.Seasons);
        Assert.Equal(ReeloLimits.Episodes, item.Seasons.Sum(s => s.Episodes.Count));
        Assert.DoesNotContain(item.Seasons.SelectMany(s => s.Episodes), e => e.Number == 5); // без потоков — выкинута
        Assert.Empty(ReeloValidator.Validate(item));
    }

    [Fact]
    public void Texts_genres_people_are_trimmed()
    {
        var item = ReeloMapper.ToItem("fmx", Movie([S("https://cdn/1.mp4", 1080)]) with
        {
            Title = new string('Я', 300),
            Description = "строка\nс\tпереносами " + new string('x', 3000),
            Genres = Enumerable.Range(0, 12).Select(i => $"Жанр {i} " + new string('ж', 50)).ToList(),
            Cast = Enumerable.Range(0, 30).Select(i => new Person($"Актёр {i}")).ToList(),
            Directors = Enumerable.Range(0, 9).Select(i => new Person($"Режиссёр {i}")).ToList(),
            PosterUrl = "http://insecure/poster.jpg",
            KinopoiskRating = 11,
        });
        Assert.Equal(120, item.Title.Length);
        Assert.Equal(2000, item.Description!.Length);
        Assert.DoesNotContain('\n', item.Description);
        Assert.Equal(8, item.Genres!.Count);
        Assert.All(item.Genres, g => Assert.True(g.Length <= 40));
        Assert.Equal(16, item.Cast!.Count);
        Assert.Equal(5, item.Director!.Count);
        Assert.Null(item.Poster);
        Assert.Null(item.KinopoiskRating);
        Assert.Empty(ReeloValidator.Validate(item));
    }

    [Fact]
    public void List_is_capped_at_200_and_deduplicated()
    {
        var cards = Enumerable.Range(0, 300).Select(i => new ContentCard { LocalId = (i % 250).ToString(), Kind = ContentKind.Movie, Title = "x" }).ToList();
        var list = ReeloMapper.ToList("fmx", new ContentPage(cards, true));
        Assert.Equal(200, list.Items.Count);
        Assert.Equal(list.Items.Count, list.Items.Select(i => i.Id).Distinct().Count());
        Assert.All(list.Items, i => Assert.True(i.DetailsPending));
        Assert.Empty(ReeloValidator.Validate(list));
    }

    [Fact]
    public void Validator_catches_violations()
    {
        var bad = new ItemDto
        {
            Id = "fmx:1",
            Type = "film",
            Title = "",
            Poster = "http://x/p.jpg",
            Streams = Enumerable.Range(0, 17).Select(i => new StreamDto($"https://c/{i}", "flv") { Height = 100 }).ToList(),
        };
        var errors = ReeloValidator.Validate(bad);
        Assert.Contains(errors, e => e.Contains("fmx:1"));
        Assert.Contains(errors, e => e.Contains("streams > 16"));
        Assert.Contains(errors, e => e.Contains("format"));
        Assert.Contains(errors, e => e.Contains("height"));
        Assert.Contains(errors, e => e.Contains("poster"));
        Assert.Contains(errors, e => e.Contains("type"));
    }

    [Fact]
    public void Validator_catches_manifest_limits()
    {
        var rows = Enumerable.Range(0, 13).Select(i => new RowDto($"r{i}", "R", $"rows/{i}.json")).ToList();
        var m = new ManifestV2
        {
            Id = "KTV",
            Name = "KTV",
            Ttl = 10,
            Capabilities = new CapabilitiesDto { Catalog = new CatalogCapabilityDto { PrimaryCandidate = true, Rows = rows } },
        };
        var errors = ReeloValidator.Validate(m);
        Assert.Contains(errors, e => e.Contains("rows > 12"));
        Assert.Contains(errors, e => e.Contains("id 'KTV'"));
        Assert.Contains(errors, e => e.Contains("ttl"));
        Assert.Contains(errors, e => e.Contains("primaryCandidate"));
    }

    [Fact]
    public void Validator_catches_size_limits()
    {
        var huge = new string('ж', 1000);
        var items = Enumerable.Range(0, 200).Select(i => new ItemDto
        {
            Id = $"fmx.{i}", Type = "movie", Title = "x", DetailsPending = true,
            Description = huge + huge, // 2000 символов UTF-8 ≈ 4 КБ, ×200 < 2 МБ
        }).ToList();
        Assert.Empty(ReeloValidator.Validate(new ListResponse(items, false)));
        var bigger = items.Select(i => i with { Genres = Enumerable.Range(0, 8).Select(_ => new string('ж', 40)).ToList(), Countries = Enumerable.Range(0, 1000).Select(c => $"Страна {c}").ToList() }).ToList();
        Assert.Contains(ReeloValidator.Validate(new ListResponse(bigger, false)), e => e.Contains("2 МБ"));
    }

    [Fact]
    public void Filters_validation()
    {
        var ok = new FiltersResponse([new FilterDto("sort", "Сортировка", [new OptionDto("date", "Новые")])]);
        Assert.Empty(ReeloValidator.Validate(ok));
        var bad = new FiltersResponse([new FilterDto("quality", "Q", []), new FilterDto("genre", "Ж", Enumerable.Range(0, 301).Select(i => new OptionDto($"{i}", "x")).ToList())]);
        var errors = ReeloValidator.Validate(bad);
        Assert.Contains(errors, e => e.Contains("quality"));
        Assert.Contains(errors, e => e.Contains("options > 300"));
    }
}
