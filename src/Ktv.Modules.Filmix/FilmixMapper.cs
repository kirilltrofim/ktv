using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ktv.Modules.Abstractions;

namespace Ktv.Modules.Filmix;

/// <summary>
/// Разбор ответов Filmix в нейтральные модели. Форматы восстановлены по открытым клиентам (go-filmix, Lampa, Lampac),
/// всё помечено <c>TODO: verify live</c> до съёмки реальных фикстур зондом.
/// </summary>
internal static partial class FilmixMapper
{
    /// <summary>Номер раздела Filmix для сериалов в поле <c>section</c>. // TODO: verify live — 93 (мультсериалы) тоже сериал?</summary>
    private static readonly HashSet<int> SerialSections = [7, 93];

    [GeneratedRegex(@"(\d{4})$")]
    private static partial Regex TrailingYear();

    [GeneratedRegex(@"\[([\d,\s]+)\]")]
    private static partial Regex QualityList();

    [GeneratedRegex(@"_(\d{3,4})\.mp4")]
    private static partial Regex SingleQuality();

    [GeneratedRegex(@"/s/([^/]+)/")]
    private static partial Regex LivehashSegment();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    /// <summary>Список карточек из <c>catalog</c>/<c>search</c>: массив или объект-словарь.</summary>
    public static List<ContentCard> ParseCards(JsonElement root, ContentKind? forcedKind)
    {
        var items = root.ValueKind switch
        {
            JsonValueKind.Array => root.EnumerateArray().ToList(),
            JsonValueKind.Object when root.Prop("items") is { ValueKind: JsonValueKind.Array } a => a.EnumerateArray().ToList(),
            JsonValueKind.Object => root.EnumerateObject().Select(p => p.Value).Where(v => v.ValueKind == JsonValueKind.Object).ToList(),
            _ => [],
        };
        var result = new List<ContentCard>();
        foreach (var x in items)
            if (ParseCard(x, forcedKind) is { } card) result.Add(card);
        return result;
    }

    /// <summary>Карточка списка.</summary>
    public static ContentCard? ParseCard(JsonElement x, ContentKind? forcedKind)
    {
        var id = x.Str("id");
        var title = x.Str("title");
        if (id is null || !id.All(char.IsAsciiDigit) || title is null) return null;
        return new ContentCard
        {
            LocalId = id,
            Kind = forcedKind ?? KindOf(x),
            Title = title,
            OriginalTitle = NullIfSame(x.Str("original_title"), title),
            Year = YearOf(x),
            PosterUrl = Image(x.Str("poster")),
            Quality = x.Str("quality"),
        };
    }

    /// <summary>Полная карточка из <c>post/{id}</c>. <paramref name="qualityCap"/> — потолок качества тарифа.</summary>
    public static ContentDetails? ParsePost(JsonElement post, string localId, int qualityCap, int qualitiesPerVoice, string? livehash)
    {
        if (post.ValueKind != JsonValueKind.Object) return null;
        var title = post.Str("title");
        if (title is null) return null;

        var links = post.Prop("player_links");
        var movie = links?.Prop("movie");
        var playlist = links?.Prop("playlist");
        var seasons = playlist is { ValueKind: JsonValueKind.Object } p
            ? ParsePlaylist(p, qualityCap, qualitiesPerVoice, livehash)
            : [];
        var streams = seasons.Count == 0 && movie is { ValueKind: JsonValueKind.Array } m
            ? SelectStreams(m.EnumerateArray().Select(v => (Voice: v.Str("translation") ?? "Оригинал", Link: v.Str("link"), Qualities: (JsonElement?)v.Prop("qualities"))), qualityCap, qualitiesPerVoice, livehash)
            : [];

        return new ContentDetails
        {
            LocalId = localId,
            Kind = seasons.Count > 0 || KindOf(post) == ContentKind.Serial ? ContentKind.Serial : ContentKind.Movie,
            Title = title,
            OriginalTitle = NullIfSame(post.Str("original_title"), title),
            Year = YearOf(post),
            PosterUrl = Image(post.Str("poster")),
            Description = StripHtml(post.Str("short_story")),
            Genres = post.Strings("categories"),
            Countries = post.Strings("countries"),
            KinopoiskRating = post.Double("kp_rating"),
            ImdbRating = post.Double("imdb_rating"),
            // TODO: verify live — актёры, режиссёр, imdb/kp id в post/{id}.
            Directors = post.Strings("directors").Select(n => new Person(n)).ToList(),
            Cast = post.Strings("actors").Select(n => new Person(n)).ToList(),
            Quality = post.Str("quality"),
            Streams = streams,
            Seasons = seasons,
        };
    }

    /// <summary>
    /// <c>playlist: { "&lt;сезон&gt;": { "&lt;озвучка&gt;": [ {link, qualities?} ] | { "&lt;серия&gt;": {...} } } }</c>.
    /// Reelo держит озвучки внутри серии (<c>audio</c> у потока), поэтому переворачиваем: сезон → серия → озвучки.
    /// </summary>
    private static List<Season> ParsePlaylist(JsonElement playlist, int qualityCap, int qualitiesPerVoice, string? livehash)
    {
        var seasons = new List<Season>();
        foreach (var seasonProp in playlist.EnumerateObject())
        {
            if (NumberOf(seasonProp.Name) is not { } seasonNumber || seasonProp.Value.ValueKind != JsonValueKind.Object) continue;
            var episodes = new SortedDictionary<int, List<(string Voice, string? Link, JsonElement? Qualities)>>();
            foreach (var voiceProp in seasonProp.Value.EnumerateObject())
            {
                var voice = voiceProp.Name;
                IEnumerable<(int?, JsonElement)> entries = voiceProp.Value.ValueKind switch
                {
                    JsonValueKind.Array => voiceProp.Value.EnumerateArray().Select((e, i) => (e.Int("episode") ?? (int?)(i + 1), e)),
                    JsonValueKind.Object => voiceProp.Value.EnumerateObject().Select(e => (NumberOf(e.Name) ?? e.Value.Int("episode"), e.Value)),
                    _ => [],
                };
                foreach (var (number, entry) in entries)
                {
                    if (number is not { } n) continue;
                    if (!episodes.TryGetValue(n, out var list)) episodes[n] = list = [];
                    list.Add((voice, entry.Str("link"), entry.Prop("qualities")));
                }
            }
            var eps = episodes
                .Select(kv => new Episode(kv.Key, $"Серия {kv.Key}", SelectStreams(kv.Value, qualityCap, qualitiesPerVoice, livehash)))
                .Where(e => e.Streams.Count > 0)
                .ToList();
            if (eps.Count > 0) seasons.Add(new Season(seasonNumber, $"Сезон {seasonNumber}", eps));
        }
        return seasons.OrderBy(s => s.Number).ToList();
    }

    /// <summary>
    /// Потоки = озвучка × качество, не больше 16: на озвучку 1–2 лучших качества в пределах тарифа;
    /// если озвучек много — по одному качеству; порядок озвучек — как у Filmix.
    /// </summary>
    public static List<MediaStream> SelectStreams(IEnumerable<(string Voice, string? Link, JsonElement? Qualities)> voices, int qualityCap, int qualitiesPerVoice, string? livehash)
    {
        var expanded = voices
            .Where(v => !string.IsNullOrEmpty(v.Link))
            .Select(v => (v.Voice, Variants: ExpandLink(v.Link!, v.Qualities, livehash)))
            .Where(v => v.Variants.Count > 0)
            .GroupBy(v => v.Voice).Select(g => g.First())
            .ToList();
        if (expanded.Count == 0) return [];

        var perVoice = Math.Clamp(qualitiesPerVoice, 1, 2);
        if (expanded.Count * perVoice > 16) perVoice = 1;

        var streams = new List<MediaStream>();
        foreach (var (voice, variants) in expanded.Take(16))
        {
            var allowed = variants.Where(v => v.Height <= qualityCap).OrderByDescending(v => v.Height).ToList();
            if (allowed.Count == 0) allowed = [variants.MinBy(v => v.Height)]; // ниже потолка нет — самое низкое
            var audio = new AudioTrack(voice, voice, null);
            foreach (var (url, height) in allowed.Take(perVoice))
                streams.Add(new MediaStream(url, StreamFormat.Mp4, height) { Label = $"{height}p", Audio = audio });
        }
        return streams.Take(16).ToList();
    }

    /// <summary>
    /// Шаблон ссылки → конкретные ссылки по качествам:
    /// <c>..._[1080,720,480].mp4</c> (старый вид) или <c>..._%s.mp4</c> + <c>qualities</c>; иначе одиночная ссылка.
    /// </summary>
    public static List<(string Url, int Height)> ExpandLink(string link, JsonElement? qualities, string? livehash)
    {
        // Схему потока не трогаем: если CDN отдаёт только http, Reelo сыграет его на нативных клиентах. // TODO: verify live — есть ли https у CDN.
        link = ReplaceLivehash(link, livehash);
        if (link.StartsWith("//", StringComparison.Ordinal)) link = "https:" + link;
        var result = new List<(string, int)>();
        var bracket = QualityList().Match(link);
        if (bracket.Success)
        {
            foreach (var q in bracket.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (int.TryParse(q, CultureInfo.InvariantCulture, out var h))
                    result.Add((link.Remove(bracket.Index, bracket.Length).Insert(bracket.Index, q), h));
        }
        else if (link.Contains("%s", StringComparison.Ordinal) && qualities is { ValueKind: JsonValueKind.Array } qs)
        {
            foreach (var q in qs.EnumerateArray())
                if (FilmixJson.AsInt(q) is { } h)
                    result.Add((link.Replace("%s", h.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal), h));
        }
        else if (SingleQuality().Match(link) is { Success: true } single)
        {
            result.Add((link, int.Parse(single.Groups[1].Value, CultureInfo.InvariantCulture)));
        }
        return result.Where(r => r.Item2 is >= 144 and <= 4320).DistinctBy(r => r.Item2).ToList();
    }

    /// <summary>Подменить сегмент <c>/s/{livehash}/</c> свежим хэшем.</summary>
    public static string ReplaceLivehash(string link, string? livehash) =>
        string.IsNullOrEmpty(livehash) ? link : LivehashSegment().Replace(link, $"/s/{livehash}/", 1);

    /// <summary>Достать livehash из ссылки.</summary>
    public static string? ExtractLivehash(JsonElement post)
    {
        var links = post.Prop("player_links");
        var first = links?.Prop("movie") is { ValueKind: JsonValueKind.Array } m ? m.EnumerateArray().Select(v => v.Str("link")).FirstOrDefault(l => l is not null) : null;
        return first is not null && LivehashSegment().Match(first) is { Success: true } match ? match.Groups[1].Value : null;
    }

    /// <summary>Потолок качества по профилю: гость 480, без Pro 720, Pro 1080, Pro+ 2160.</summary>
    public static int QualityCap(JsonElement? profile)
    {
        if (profile is not { } p) return 480;
        var user = p.Prop("user_data") ?? p;
        if (user.Str("login") is null) return 480;
        if (user.Bool("is_pro_plus")) return 2160;
        if (user.Bool("is_pro")) return 1080;
        return 720;
    }

    private static ContentKind KindOf(JsonElement x) =>
        x.Int("section") is { } s && SerialSections.Contains(s) ? ContentKind.Serial : ContentKind.Movie;

    /// <summary>Год: поле <c>year</c>, иначе хвост <c>alt_name</c> (<c>...-2024</c>) — он надёжнее у поиска.</summary>
    private static int? YearOf(JsonElement x)
    {
        if (x.Int("year") is { } y and > 1800) return y;
        return x.Str("alt_name") is { } alt && TrailingYear().Match(alt) is { Success: true } m ? int.Parse(m.Value, CultureInfo.InvariantCulture) : null;
    }

    private static int? NumberOf(string s) =>
        Digits().Match(s) is { Success: true } m && int.TryParse(m.Value, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static string? NullIfSame(string? value, string title) =>
        string.IsNullOrWhiteSpace(value) || string.Equals(value, title, StringComparison.OrdinalIgnoreCase) ? null : value;

    /// <summary>Картинки: <c>//host</c> и <c>http://</c> → <c>https://</c>. // TODO: verify live — CDN постеров отдаёт https.</summary>
    private static string? Image(string? url) => string.IsNullOrWhiteSpace(url) ? null : FixScheme(url);

    private static string FixScheme(string url) =>
        url.StartsWith("//", StringComparison.Ordinal) ? "https:" + url
        : url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "https://" + url[7..]
        : url;

    private static string? StripHtml(string? html) =>
        html is null ? null : WebUtility().Replace(System.Net.WebUtility.HtmlDecode(html), " ").Trim();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex WebUtility();
}
