using System.Text.RegularExpressions;
using Ktv.Core.Ids;

namespace Ktv.Core.Reelo;

/// <summary>
/// Проверка ответов на лимиты и правила контракта Reelo. Используется в тестах и в отладочном эндпоинте.
/// Возвращает список нарушений; пустой список — всё в порядке.
/// </summary>
public static partial class ReeloValidator
{
    private static readonly HashSet<string> ForbiddenIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "constructor", "prototype", "__proto__", "hasownproperty", "isprototypeof", "propertyisenumerable",
        "tostring", "tolocalestring", "valueof", "__definegetter__", "__definesetter__", "__lookupgetter__", "__lookupsetter__",
    };

    private static readonly HashSet<string> FilterKeys = ["genre", "country", "year", "minRating", "minKinopoiskRating", "minImdbRating", "sort"];
    private static readonly HashSet<string> HomeSlots = ["movies", "series", "popular", "topRated"];
    private static readonly HashSet<string> SectionIcons = ["movies", "series", "display", "video", "buffer", "audio", "cartoons"];
    private static readonly HashSet<string> Formats = ["hls", "mp4", "mkv", "webm", "avi", "mpegts"];
    private static readonly HashSet<string> Types = ["movie", "serial", "other"];
    private static readonly HashSet<string> SettingTypes = ["text", "secret", "url", "toggle", "select"];

    [GeneratedRegex("^[a-z0-9][a-z0-9.-]{0,63}$")]
    private static partial Regex ManifestIdPattern();

    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,63}$")]
    private static partial Regex EntryIdPattern();

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9_-]{0,31}$")]
    private static partial Regex SettingKeyPattern();

    /// <summary>Манифест v2.</summary>
    /// <param name="m">Манифест.</param>
    /// <param name="manifestUrl">Адрес манифеста: для проверки, что auth и filters на его origin. <c>null</c> — абсолютные адреса считаются чужими.</param>
    public static IReadOnlyList<string> Validate(ManifestV2 m, Uri? manifestUrl = null)
    {
        bool IsForeign(string url) => IsForeignTo(url, manifestUrl);
        var e = new List<string>();
        if (m.ReeloPlugin != 2) e.Add("reeloPlugin должен быть 2");
        if (!ManifestIdPattern().IsMatch(m.Id) || ForbiddenIds.Contains(m.Id)) e.Add($"id '{m.Id}' недопустим");
        Len(e, "name", m.Name, 1, 80);
        Len(e, "description", m.Description, 0, 240);
        Len(e, "version", m.Version, 0, 40);
        Len(e, "author", m.Author, 0, 60);
        if (m.Homepage is not null && !m.Homepage.StartsWith("https://", StringComparison.Ordinal)) e.Add("homepage должен быть https");
        if (m.Runtime != "http") e.Add("runtime должен быть http");
        if (m.Ttl is < 300 or > 86400) e.Add("ttl вне 300..86400");
        if (m.Auth is { } a && (a.Type != "device-code" || IsForeign(a.Start) || IsForeign(a.Poll))) e.Add("auth: device-code, адреса на origin манифеста");
        if (m.Settings is { } settings)
        {
            if (settings.Count > ReeloLimits.Settings) e.Add($"settings > {ReeloLimits.Settings}");
            foreach (var s in settings)
            {
                if (!SettingKeyPattern().IsMatch(s.Key)) e.Add($"settings.key '{s.Key}' недопустим");
                if (!SettingTypes.Contains(s.Type)) e.Add($"settings.type '{s.Type}' недопустим");
                Len(e, $"settings[{s.Key}].title", s.Title, 1, 60);
                Len(e, $"settings[{s.Key}].hint", s.Hint, 0, 160);
                if (s.Type == "select" && (s.Options is null || s.Options.Count is 0 or > 64)) e.Add($"settings[{s.Key}]: select требует 1..64 options");
            }
        }

        var c = m.Capabilities.Catalog;
        if (c is null) { e.Add("capabilities.catalog отсутствует"); return e; }
        var rows = c.Rows ?? [];
        var sections = c.Sections ?? [];
        if (rows.Count > ReeloLimits.Rows) e.Add($"rows > {ReeloLimits.Rows}");
        if (sections.Count > ReeloLimits.Sections) e.Add($"sections > {ReeloLimits.Sections}");
        if (rows.Count + sections.Count == 0) e.Add("нет ни рядов, ни разделов");
        if (c.PrimaryCandidate && sections.Count == 0) e.Add("primaryCandidate требует непустой sections");
        foreach (var r in rows)
        {
            Entry(e, "rows", r.Id, r.Title, r.Items);
            if (r.Home is not null && !HomeSlots.Contains(r.Home)) e.Add($"rows[{r.Id}].home '{r.Home}' недопустим");
        }
        Unique(e, "rows", rows.Select(r => r.Id));
        foreach (var s in sections)
        {
            Entry(e, "sections", s.Id, s.Title, s.Url);
            if (!s.Url.Contains("{page}", StringComparison.Ordinal)) e.Add($"sections[{s.Id}].url без {{page}} — раздел станет одностраничным");
            if (s.Type is not null && !Types.Contains(s.Type)) e.Add($"sections[{s.Id}].type недопустим");
            if (s.Icon is not null && !SectionIcons.Contains(s.Icon)) e.Add($"sections[{s.Id}].icon недопустим");
            if (s.Filters is not null && IsForeign(s.Filters)) e.Add($"sections[{s.Id}].filters должен быть на origin манифеста");
        }
        Unique(e, "sections", sections.Select(s => s.Id));
        if (c.Search is not null && !c.Search.Contains("{query}", StringComparison.Ordinal)) e.Add("search без {query}");
        if (c.Item is not null && !c.Item.Contains("{id}", StringComparison.Ordinal)) e.Add("item без {id}");
        if (c.FreshStreams == true && c.Item is null) e.Add("freshStreams требует item");
        if (ReeloJson.SizeOf(m) > ReeloLimits.ManifestBytes) e.Add("манифест > 256 КБ");
        return e;
    }

    /// <summary>Страница списка.</summary>
    public static IReadOnlyList<string> Validate(ListResponse list)
    {
        var e = new List<string>();
        if (list.Items.Count > ReeloLimits.PageItems) e.Add($"items > {ReeloLimits.PageItems}");
        Unique(e, "items", list.Items.Select(i => i.Id));
        foreach (var item in list.Items) ValidateItem(e, item, inList: true);
        if (ReeloJson.SizeOf(list) > ReeloLimits.ListBytes) e.Add("список > 2 МБ");
        return e;
    }

    /// <summary>Полная карточка.</summary>
    public static IReadOnlyList<string> Validate(ItemDto item)
    {
        var e = new List<string>();
        ValidateItem(e, item, inList: false);
        if (ReeloJson.SizeOf(item) > ReeloLimits.ListBytes) e.Add("item > 2 МБ");
        return e;
    }

    /// <summary>Справочник фильтров.</summary>
    public static IReadOnlyList<string> Validate(FiltersResponse filters)
    {
        var e = new List<string>();
        if (filters.Filters.Count > ReeloLimits.FilterDefinitions) e.Add($"filters > {ReeloLimits.FilterDefinitions}");
        Unique(e, "filters", filters.Filters.Select(f => f.Key));
        foreach (var f in filters.Filters)
        {
            if (!FilterKeys.Contains(f.Key)) e.Add($"filters.key '{f.Key}' недопустим");
            Len(e, $"filters[{f.Key}].title", f.Title, 1, 60);
            if (f.Options.Count > ReeloLimits.FilterOptions) e.Add($"filters[{f.Key}].options > {ReeloLimits.FilterOptions}");
            if (f.Options.Count == 0 && f.Year is null) e.Add($"filters[{f.Key}] без options и year");
            foreach (var o in f.Options)
            {
                Len(e, $"filters[{f.Key}].options.id", o.Id, 1, 120);
                Len(e, $"filters[{f.Key}].options.title", o.Title, 1, 100);
                if (o.Id.Any(char.IsControl)) e.Add($"filters[{f.Key}].options.id содержит управляющие символы");
            }
            if (f.Year is { } y && (y.Min < 1800 || y.Max > 2200 || y.Min > y.Max)) e.Add("filters.year вне 1800..2200");
        }
        if (ReeloJson.SizeOf(filters) > ReeloLimits.FiltersBytes) e.Add("справочник фильтров > 256 КБ");
        return e;
    }

    /// <summary>Ответ <c>auth/start</c>.</summary>
    public static IReadOnlyList<string> Validate(AuthStartResponse r)
    {
        var e = new List<string>();
        Len(e, "code", r.Code, 1, ReeloLimits.CodeLength);
        Len(e, "url", r.Url, 1, ReeloLimits.AuthUrlLength);
        Len(e, "session", r.Session, 1, ReeloLimits.SessionLength);
        if (r.Interval is < 2 or > 60) e.Add("interval вне 2..60");
        if (r.ExpiresIn is < 1 or > ReeloLimits.AuthExpiresInMax) e.Add("expiresIn вне 1..1800");
        return e;
    }

    private static void ValidateItem(List<string> e, ItemDto i, bool inList)
    {
        if (!KtvId.ReeloIdPattern().IsMatch(i.Id) || ForbiddenIds.Contains(i.Id)) e.Add($"id '{i.Id}' недопустим");
        if (!Types.Contains(i.Type)) e.Add($"[{i.Id}] type недопустим");
        Len(e, $"[{i.Id}].title", i.Title, 1, ReeloLimits.TitleLength);
        Len(e, $"[{i.Id}].originalTitle", i.OriginalTitle, 0, ReeloLimits.TitleLength);
        Len(e, $"[{i.Id}].description", i.Description, 0, ReeloLimits.DescriptionLength);
        if (i.Genres is { } g && (g.Count > ReeloLimits.Genres || g.Any(x => x.Length > ReeloLimits.GenreLength))) e.Add($"[{i.Id}] genres > 8×40");
        if (i.Director is { Count: > ReeloLimits.Directors }) e.Add($"[{i.Id}] director > 5");
        if (i.Cast is { Count: > ReeloLimits.Cast }) e.Add($"[{i.Id}] cast > 16");
        foreach (var (name, url) in new[] { ("poster", i.Poster), ("backdrop", i.Backdrop) })
            if (url is not null && !url.StartsWith("https://", StringComparison.Ordinal)) e.Add($"[{i.Id}] {name} не https");
        foreach (var (name, r) in new[] { ("kinopoiskRating", i.KinopoiskRating), ("imdbRating", i.ImdbRating) })
            if (r is < 0 or > 10) e.Add($"[{i.Id}] {name} вне 0..10");
        if (i.Seasons is { Count: > 0 } && i.Type != "serial") e.Add($"[{i.Id}] seasons у не-сериала");
        if (i.Streams is not null) ValidateStreams(e, i.Id, i.Streams);
        if (i.Seasons is { } seasons)
        {
            if (seasons.Count > ReeloLimits.Seasons) e.Add($"[{i.Id}] seasons > 60");
            if (seasons.Sum(s => s.Episodes.Count) > ReeloLimits.Episodes) e.Add($"[{i.Id}] episodes > 400");
            foreach (var s in seasons)
            {
                if (s.Number is < 0 or > 999) e.Add($"[{i.Id}] season.number вне 0..999");
                foreach (var ep in s.Episodes)
                {
                    if (ep.Number is < 0 or > 9999) e.Add($"[{i.Id}] episode.number вне 0..9999");
                    if (ep.Streams.Count == 0) e.Add($"[{i.Id}] s{s.Number}e{ep.Number} без потоков");
                    ValidateStreams(e, $"{i.Id} s{s.Number}e{ep.Number}", ep.Streams);
                }
            }
        }
        var playable = i.Streams is { Count: > 0 } || i.Seasons is { Count: > 0 };
        if (!playable && i.DetailsPending != true) e.Add($"[{i.Id}] без потоков и сезонов и без detailsPending — клиент не покажет");
        if (!inList && i.DetailsPending == true) e.Add($"[{i.Id}] item не должен быть detailsPending");
    }

    private static void ValidateStreams(List<string> e, string where, IReadOnlyList<StreamDto> streams)
    {
        if (streams.Count > ReeloLimits.Streams) e.Add($"[{where}] streams > 16");
        foreach (var s in streams)
        {
            if (!Uri.TryCreate(s.Url, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http")) e.Add($"[{where}] stream.url недопустим");
            if (!Formats.Contains(s.Format)) e.Add($"[{where}] stream.format '{s.Format}' недопустим");
            if (s.Height is < 144 or > 4320) e.Add($"[{where}] stream.height вне 144..4320");
            if (s.Audio is { } a && (a.Id.Length == 0 || a.Label.Length == 0)) e.Add($"[{where}] audio без id/label");
        }
    }

    private static void Entry(List<string> e, string kind, string id, string title, string url)
    {
        if (!EntryIdPattern().IsMatch(id) || ForbiddenIds.Contains(id)) e.Add($"{kind}.id '{id}' недопустим");
        Len(e, $"{kind}[{id}].title", title, 1, 120);
        if (url.Length == 0) e.Add($"{kind}[{id}] без адреса");
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) e.Add($"{kind}[{id}] адрес не https");
    }

    private static void Unique(List<string> e, string kind, IEnumerable<string> ids)
    {
        foreach (var dup in ids.GroupBy(x => x).Where(g => g.Count() > 1)) e.Add($"{kind}: повтор id '{dup.Key}'");
    }

    private static void Len(List<string> e, string field, string? value, int min, int max)
    {
        var len = value?.Length ?? 0;
        if (value is null && min == 0) return;
        if (len < min || len > max) e.Add($"{field}: длина {len} вне {min}..{max}");
    }

    private static bool IsForeignTo(string url, Uri? manifestUrl)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var abs) || abs.Scheme is not ("http" or "https")) return false; // относительный
        return manifestUrl is null || !string.Equals(abs.GetLeftPart(UriPartial.Authority), manifestUrl.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
    }
}
