using System.Globalization;
using System.Text.Json;
using Ktv.Modules.Abstractions;

namespace Ktv.Modules.Kinopub;

/// <summary>Ответы Kinopub → нейтральные модели модуля. Без сетевых вызовов — покрывается фикстурами.</summary>
internal static class KinopubMapper
{
    /// <summary>Типы с сезонами.</summary>
    private static readonly HashSet<string> SerialTypes = ["serial", "docuserial", "tvshow"];

    /// <summary>Список <c>{ items, pagination }</c>.</summary>
    public static ContentPage ParsePage(JsonElement root)
    {
        var items = root.Prop("items") is { ValueKind: JsonValueKind.Array } array
            ? array.EnumerateArray().Select(ParseCard).OfType<ContentCard>().ToList()
            : [];
        return new ContentPage(items, HasNext(root.Prop("pagination")));
    }

    /// <summary>
    /// Есть ли следующая страница. В доке <c>pagination { total, current, perpage }</c> без пояснения, что такое total.
    /// TODO: verify live — total = число страниц (как в клиентах Kinopub) или элементов; total_items, если есть, — элементы.
    /// </summary>
    internal static bool HasNext(JsonElement? pagination)
    {
        if (pagination is not { } p) return false;
        var current = p.Int("current") ?? 1;
        if (p.Int("total_items") is { } totalItems && p.Int("perpage") is { } perPage and > 0)
            return current * perPage < totalItems;
        return p.Int("total") is { } total && current < total;
    }

    /// <summary>Карточка из элемента списка или <c>item</c> карточки.</summary>
    public static ContentCard? ParseCard(JsonElement e)
    {
        var id = e.Str("id");
        var rawTitle = e.Str("title");
        if (id is null || rawTitle is null) return null;
        var (title, original) = SplitTitle(rawTitle);
        return new ContentCard
        {
            LocalId = id,
            Kind = KindOf(e.Str("type")),
            Title = title,
            OriginalTitle = original,
            Year = e.Int("year") is { } y and > 1800 ? y : null,
            PosterUrl = Poster(e),
            BackdropUrl = e.Prop("posters") is { } p ? p.Str("wide") : null, // TODO: verify live — есть ли широкий постер
            Description = e.Str("plot"),
            Genres = Titles(e, "genres"),
            Countries = Titles(e, "countries"),
            KinopoiskRating = Rating(e.Double("kinopoisk_rating")),
            ImdbRating = Rating(e.Double("imdb_rating")),
            ImdbId = e.Int("imdb") is { } imdb and > 0 ? "tt" + imdb.ToString("D7", CultureInfo.InvariantCulture) : null,
            Quality = e.Int("quality") is { } q and > 0 ? q.ToString(CultureInfo.InvariantCulture) + "p" : null,
            Directors = People(e.Str("director")),
            Cast = People(e.Str("cast")),
        };
    }

    /// <summary>
    /// Карточка <c>GET /v1/items/{id}</c>. Фильм: потоки из единственного <c>videos[]</c>; многосерийный фильм и
    /// сериалы: сезоны. Видео без файлов пропускаются (ссылки придут отдельным запросом, см. <c>media-links</c>).
    /// </summary>
    public static ContentDetails? ParseItem(JsonElement root)
    {
        var item = root.Prop("item") ?? root;
        if (ParseCard(item) is not { } card) return null;

        var seasons = new List<Season>();
        if (item.Prop("seasons") is { ValueKind: JsonValueKind.Array } seasonArray)
        {
            var index = 0;
            foreach (var s in seasonArray.EnumerateArray())
            {
                index++;
                var episodes = Episodes(s.Prop("episodes"));
                if (episodes.Count > 0) seasons.Add(new Season(s.Int("number") ?? index, s.Str("title"), episodes));
            }
        }

        var videos = item.Prop("videos") is { ValueKind: JsonValueKind.Array } videoArray ? videoArray.EnumerateArray().ToList() : [];
        IReadOnlyList<MediaStream> streams = [];
        if (seasons.Count == 0 && videos.Count == 1)
            streams = Streams(videos[0]);
        else if (seasons.Count == 0 && videos.Count > 1)
        {
            var episodes = Episodes(item.Prop("videos"));
            if (episodes.Count > 0) seasons.Add(new Season(1, null, episodes));
        }

        return new ContentDetails
        {
            LocalId = card.LocalId,
            Kind = seasons.Count > 0 ? ContentKind.Serial : card.Kind == ContentKind.Serial ? ContentKind.Serial : ContentKind.Movie,
            Title = card.Title,
            OriginalTitle = card.OriginalTitle,
            Year = card.Year,
            PosterUrl = card.PosterUrl,
            BackdropUrl = card.BackdropUrl,
            Description = card.Description,
            Genres = card.Genres,
            Countries = card.Countries,
            KinopoiskRating = card.KinopoiskRating,
            ImdbRating = card.ImdbRating,
            ImdbId = card.ImdbId,
            Quality = card.Quality,
            Directors = card.Directors,
            Cast = card.Cast,
            Streams = streams,
            Seasons = seasons,
            DurationSeconds = item.Prop("duration") is { } d ? d.Int("total") ?? d.Int("average") : null,
        };
    }

    /// <summary>id media единственного видео фильма — для <c>media-links</c>, когда в карточке нет файлов.</summary>
    public static string? SingleVideoMediaId(JsonElement root)
    {
        var item = root.Prop("item") ?? root;
        return item.Prop("videos") is { ValueKind: JsonValueKind.Array } v && v.GetArrayLength() == 1 ? v[0].Str("id") : null;
    }

    /// <summary>
    /// Потоки из <c>files[]</c> (карточка: <c>url</c>, media-links: <c>urls</c>). Предпочтение HLS4 — в нём все
    /// аудиодорожки, переключаются в плеере; затем HLS2, HLS, прямой MP4. Высота — из <c>quality</c> («1080p»).
    /// </summary>
    public static IReadOnlyList<MediaStream> Streams(JsonElement video)
    {
        if (video.Prop("files") is not { ValueKind: JsonValueKind.Array } files) return [];
        var streams = new List<MediaStream>();
        foreach (var f in files.EnumerateArray())
        {
            var urls = f.Prop("urls") ?? f.Prop("url");
            if (urls is not { ValueKind: JsonValueKind.Object } u) continue;
            var (url, format) = u.Str("hls4") is { } h4 ? (h4, StreamFormat.Hls)
                : u.Str("hls2") is { } h2 ? (h2, StreamFormat.Hls)
                : u.Str("hls") is { } h ? (h, StreamFormat.Hls)
                : u.Str("http") is { } m ? (m, StreamFormat.Mp4)
                : default;
            if (url is null) continue;
            var height = QualityHeight(f.Str("quality")) ?? f.Int("h");
            streams.Add(new MediaStream(url, format, height) { Label = f.Str("quality") });
        }
        return streams.OrderByDescending(s => s.Height ?? 0).ToList();
    }

    private static List<Episode> Episodes(JsonElement? array)
    {
        if (array is not { ValueKind: JsonValueKind.Array } a) return [];
        var episodes = new List<Episode>();
        var index = 0;
        foreach (var e in a.EnumerateArray())
        {
            index++;
            var streams = Streams(e);
            if (streams.Count == 0) continue; // TODO: verify live — серии без files (nolinks по умолчанию) → media-links
            episodes.Add(new Episode(e.Int("number") ?? index, e.Str("title"), streams)
            {
                DurationSeconds = e.Int("duration"),
                ThumbnailUrl = e.Str("thumbnail"),
            });
        }
        return episodes;
    }

    private static int? QualityHeight(string? quality) =>
        quality is not null && int.TryParse(quality.TrimEnd('p', 'P'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var h) && h is >= 144 and <= 4320 ? h : null;

    private static ContentKind KindOf(string? type) =>
        type is null ? ContentKind.Other : SerialTypes.Contains(type) ? ContentKind.Serial : ContentKind.Movie;

    /// <summary>«Рус / Orig» → (Рус, Orig).</summary>
    internal static (string Title, string? Original) SplitTitle(string raw)
    {
        var slash = raw.IndexOf(" / ", StringComparison.Ordinal);
        if (slash < 0) return (raw.Trim(), null);
        var title = raw[..slash].Trim();
        var original = raw[(slash + 3)..].Trim();
        return (title.Length > 0 ? title : original, original.Length > 0 && original != title ? original : null);
    }

    private static string? Poster(JsonElement e) =>
        e.Prop("posters") is { ValueKind: JsonValueKind.Object } p ? p.Str("big") ?? p.Str("medium") ?? p.Str("small") : null;

    private static IReadOnlyList<string> Titles(JsonElement e, string name) =>
        e.Prop(name) is { ValueKind: JsonValueKind.Array } a
            ? a.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Object ? x.Str("title") : KinopubJson.AsString(x)).OfType<string>().ToList()
            : [];

    private static IReadOnlyList<Person> People(string? list) =>
        list is null ? [] : list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(n => new Person(n)).ToList();

    private static double? Rating(double? value) => value is > 0 and <= 10 ? Math.Round(value.Value, 1) : null;
}
