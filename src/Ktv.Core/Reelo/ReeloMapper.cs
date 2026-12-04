using System.Globalization;
using Ktv.Core.Ids;
using Ktv.Modules.Abstractions;

namespace Ktv.Core.Reelo;

/// <summary>
/// Маппинг нейтральных моделей модулей в DTO Reelo с соблюдением лимитов контракта:
/// лишнее обрезается, недопустимое отбрасывается — клиент Reelo так же молча отбрасывает нарушения, лучше сделать это заранее.
/// </summary>
public static class ReeloMapper
{
    /// <summary>Карточка списка: без потоков, с <c>detailsPending</c>.</summary>
    public static ItemDto ToListItem(string moduleKey, ContentCard card) =>
        MapCommon(moduleKey, card) with { DetailsPending = true };

    /// <summary>Страница списка (≤ 200 элементов, без дублей по id).</summary>
    public static ListResponse ToList(string moduleKey, ContentPage page)
    {
        var items = new List<ItemDto>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var card in page.Items)
        {
            if (!TryCompose(moduleKey, card.LocalId, out var id) || !seen.Add(id)) continue;
            items.Add(ToListItem(moduleKey, card));
            if (items.Count == ReeloLimits.PageItems) break;
        }
        return new ListResponse(items, page.HasNext);
    }

    /// <summary>Полная карточка.</summary>
    public static ItemDto ToItem(string moduleKey, ContentDetails details)
    {
        var dto = MapCommon(moduleKey, details);
        var seasons = MapSeasons(details.Seasons);
        if (seasons.Count > 0)
            return dto with { Type = "serial", Seasons = seasons, Streams = null, DetailsPending = null };

        var streams = MapStreams(details.Streams);
        return dto with
        {
            Streams = streams,
            Duration = details.DurationSeconds,
            DetailsPending = null,
        };
    }

    /// <summary>Потоки: только валидные, не больше 16, https первыми (порядок внутри групп сохраняется).</summary>
    public static IReadOnlyList<StreamDto> MapStreams(IEnumerable<MediaStream> streams) =>
        streams
            .Where(s => IsHttpUrl(s.Url))
            .Select((s, i) => (s, i))
            .OrderBy(x => x.s.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(x => x.i)
            .Take(ReeloLimits.Streams)
            .Select(x => MapStream(x.s))
            .ToList();

    private static StreamDto MapStream(MediaStream s) => new(s.Url, FormatName(s.Format))
    {
        Height = s.Height is >= 144 and <= 4320 ? s.Height : null,
        Label = s.Label ?? (s.Height is { } h ? $"{h}p" : null),
        Audio = s.Audio is { Id.Length: > 0, Label.Length: > 0 } a
            ? new AudioDto(Trim(a.Id, 64)!, Trim(a.Label, 80)!) { Lang = a.Lang }
            : null,
    };

    private static List<SeasonDto> MapSeasons(IReadOnlyList<Season> seasons)
    {
        var result = new List<SeasonDto>();
        var episodesLeft = ReeloLimits.Episodes;
        foreach (var season in seasons.Where(s => s.Number is >= 0 and <= 999).OrderBy(s => s.Number))
        {
            if (result.Count == ReeloLimits.Seasons || episodesLeft == 0) break;
            var episodes = new List<EpisodeDto>();
            foreach (var e in season.Episodes.Where(e => e.Number is >= 0 and <= 9999).OrderBy(e => e.Number))
            {
                if (episodesLeft == 0) break;
                var streams = MapStreams(e.Streams);
                if (streams.Count == 0) continue; // серия без потоков пропускается клиентом — не отдаём её
                episodes.Add(new EpisodeDto(e.Number, streams)
                {
                    Title = Trim(e.Title, ReeloLimits.TitleLength),
                    Description = Trim(e.Description, ReeloLimits.DescriptionLength),
                    Duration = e.DurationSeconds,
                    Thumbnail = HttpsOrNull(e.ThumbnailUrl),
                });
                episodesLeft--;
            }
            if (episodes.Count > 0)
                result.Add(new SeasonDto(season.Number, episodes) { Title = Trim(season.Title, ReeloLimits.TitleLength) });
        }
        return result;
    }

    private static ItemDto MapCommon(string moduleKey, ContentCard card) => new()
    {
        Id = KtvId.Compose(moduleKey, card.LocalId),
        Type = KindName(card.Kind),
        Title = Trim(OneLine(card.Title), ReeloLimits.TitleLength) ?? card.LocalId,
        OriginalTitle = Trim(OneLine(card.OriginalTitle), ReeloLimits.TitleLength),
        Description = Trim(OneLine(card.Description), ReeloLimits.DescriptionLength),
        Year = card.Year is >= 1800 and <= 2200 ? card.Year : null,
        Genres = NonEmpty(card.Genres.Select(g => Trim(OneLine(g), ReeloLimits.GenreLength)!).Where(g => g.Length > 0).Distinct().Take(ReeloLimits.Genres)),
        Countries = NonEmpty(card.Countries.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct()),
        Director = NonEmpty(card.Directors.DistinctBy(p => p.Name).Take(ReeloLimits.Directors).Select(MapPerson)),
        Cast = NonEmpty(card.Cast.DistinctBy(p => p.Name).Take(ReeloLimits.Cast).Select(MapPerson)),
        Poster = HttpsOrNull(card.PosterUrl),
        Backdrop = HttpsOrNull(card.BackdropUrl),
        ImdbId = card.ImdbId,
        KinopoiskRating = Rating(card.KinopoiskRating),
        ImdbRating = Rating(card.ImdbRating),
        Age = card.Age,
        Quality = card.Quality,
    };

    private static PersonDto MapPerson(Person p) => new(p.Name) { Role = p.Role, Photo = HttpsOrNull(p.PhotoUrl) };

    private static bool TryCompose(string moduleKey, string localId, out string id)
    {
        try { id = KtvId.Compose(moduleKey, localId); return true; }
        catch (ArgumentException) { id = ""; return false; }
    }

    /// <summary>Имя типа по контракту.</summary>
    public static string KindName(ContentKind kind) => kind switch
    {
        ContentKind.Movie => "movie",
        ContentKind.Serial => "serial",
        _ => "other",
    };

    private static string FormatName(StreamFormat f) => f switch
    {
        StreamFormat.Hls => "hls",
        StreamFormat.Mp4 => "mp4",
        StreamFormat.Mkv => "mkv",
        StreamFormat.Webm => "webm",
        StreamFormat.MpegTs => "mpegts",
        _ => "mp4",
    };

    private static double? Rating(double? r) => r is > 0 and <= 10 ? Math.Round(r.Value, 1) : null;

    private static IReadOnlyList<T>? NonEmpty<T>(IEnumerable<T> items)
    {
        var list = items.ToList();
        return list.Count == 0 ? null : list;
    }

    private static bool IsHttpUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);

    /// <summary>Картинки — только https: http-картинки клиент не грузит.</summary>
    private static string? HttpsOrNull(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? url : null;

    private static string? OneLine(string? s) =>
        s is null ? null : string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Обрезать строку до лимита по текстовым элементам (не рвёт суррогатные пары).</summary>
    public static string? Trim(string? s, int max)
    {
        if (s is null) return null;
        s = s.Trim();
        if (s.Length <= max) return s;
        var info = new StringInfo(s);
        var take = Math.Min(info.LengthInTextElements, max);
        var cut = info.SubstringByTextElements(0, take);
        while (cut.Length > max) cut = new StringInfo(cut).SubstringByTextElements(0, --take);
        return cut.TrimEnd();
    }

}
