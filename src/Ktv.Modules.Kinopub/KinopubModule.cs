using System.Globalization;
using System.Text.Json;
using Ktv.Modules.Abstractions;
using Microsoft.Extensions.Options;

namespace Ktv.Modules.Kinopub;

/// <summary>
/// Модуль Kinopub (<c>kpub</c>). API отдаёт данные только с токеном, поэтому без входа ряды и разделы пусты:
/// проверка Reelo перед установкой покажет «пустой список» предупреждением, а не ошибкой.
/// Ключ не <c>kp</c>: в Reelo <c>{kp}</c> — КиноПоиск.
/// </summary>
public sealed class KinopubModule : IKtvModule
{
    /// <summary>Ключ модуля.</summary>
    public const string ModuleKey = "kpub";

    private static readonly FilterDefinition SortFilter = new(FilterKey.Sort, "Сортировка",
    [
        new FilterOption("updated-", "Обновлённые"),
        new FilterOption("created-", "Новые на сайте"),
        new FilterOption("rating-", "По рейтингу"),
        new FilterOption("views-", "По просмотрам"),
        new FilterOption("year-", "По году выхода"),
    ]);

    private static readonly Dictionary<string, (string Type, ContentKind Kind)> SectionMap = new()
    {
        ["movies"] = ("movie", ContentKind.Movie),
        ["series"] = ("serial", ContentKind.Serial),
        ["docu-movies"] = ("documovie", ContentKind.Movie),
        ["docu-series"] = ("docuserial", ContentKind.Serial),
        ["tvshows"] = ("tvshow", ContentKind.Serial),
        ["concerts"] = ("concert", ContentKind.Movie),
    };

    private static readonly Dictionary<string, (string Shortcut, string Type)> RowMap = new()
    {
        ["fresh-movies"] = ("fresh", "movie"),
        ["fresh-series"] = ("fresh", "serial"),
        ["hot-movies"] = ("hot", "movie"),
        ["popular-series"] = ("popular", "serial"),
    };

    private readonly KinopubApi _api;
    private readonly KinopubSessions _sessions;
    private readonly KinopubOptions _options;

    internal KinopubModule(KinopubApi api, KinopubSessions sessions, IOptions<KinopubOptions> options)
    {
        _api = api;
        _sessions = sessions;
        _options = options.Value;
    }

    /// <inheritdoc />
    public string Key => ModuleKey;

    /// <inheritdoc />
    public string DisplayName => "Kinopub";

    /// <inheritdoc />
    public ModuleCapabilities Capabilities { get; } = new(Search: true, Link: true, FreshStreams: true);

    /// <inheritdoc />
    public IReadOnlyList<RowDefinition> GetRows() =>
    [
        new("fresh-movies", "Свежие фильмы", HomeSlot.Movies),
        new("fresh-series", "Свежие сериалы", HomeSlot.Series),
        new("hot-movies", "Горячие фильмы", HomeSlot.Popular),
        new("popular-series", "Популярные сериалы"),
    ];

    /// <inheritdoc />
    public IReadOnlyList<SectionDefinition> GetSections() =>
    [
        new("movies", "Фильмы", ContentKind.Movie, SectionIcon.Movies) { Filters = [SortFilter] },
        new("series", "Сериалы", ContentKind.Serial, SectionIcon.Series) { Filters = [SortFilter] },
        new("docu-movies", "Документальные фильмы", ContentKind.Movie, SectionIcon.Video) { Filters = [SortFilter] },
        new("docu-series", "Документальные сериалы", ContentKind.Serial, SectionIcon.Video) { Filters = [SortFilter] },
        new("tvshows", "ТВ-шоу", ContentKind.Serial, SectionIcon.Series) { Filters = [SortFilter] },
        new("concerts", "Концерты", ContentKind.Movie, SectionIcon.Video) { Filters = [SortFilter] },
    ];

    /// <inheritdoc />
    public async Task<ContentPage> GetRowItemsAsync(string rowId, ModuleContext context, CancellationToken cancellationToken)
    {
        if (!RowMap.TryGetValue(rowId, out var row) || context.Credential is null) return ContentPage.Empty;
        // TODO: verify live — у shortcut'ов в доке «page=0» по умолчанию; первой страницей считаем 1.
        var root = await GetAsync(context.Credential, $"v1/items/{row.Shortcut}", [("type", row.Type), ("page", "1"), ("perpage", PerPage)], cancellationToken).ConfigureAwait(false);
        return KinopubMapper.ParsePage(root) with { HasNext = false };
    }

    /// <inheritdoc />
    public async Task<ContentPage> GetCatalogAsync(string sectionId, IReadOnlyDictionary<string, string> filters, int page, ModuleContext context, CancellationToken cancellationToken)
    {
        if (!SectionMap.TryGetValue(sectionId, out var section) || context.Credential is null) return ContentPage.Empty;
        var sort = filters.TryGetValue("sort", out var s) ? s : "updated-";
        var root = await GetAsync(context.Credential, "v1/items",
            [("type", section.Type), ("sort", sort), ("page", Page(page)), ("perpage", PerPage)], cancellationToken).ConfigureAwait(false);
        return KinopubMapper.ParsePage(root);
    }

    /// <inheritdoc />
    public async Task<ContentPage> SearchAsync(string query, int page, ModuleContext context, CancellationToken cancellationToken)
    {
        if (context.Credential is null) return ContentPage.Empty;
        // TODO: verify live — пагинация поиска (в доке только perpage).
        var root = await GetAsync(context.Credential, "v1/items/search",
            [("q", query), ("page", Page(page)), ("perpage", PerPage)], cancellationToken).ConfigureAwait(false);
        return KinopubMapper.ParsePage(root);
    }

    /// <inheritdoc />
    public async Task<ContentDetails?> GetItemAsync(string localId, ModuleContext context, CancellationToken cancellationToken)
    {
        if (localId.Length == 0 || !localId.All(char.IsAsciiDigit)) return null;
        if (context.Credential is null) throw new ModuleUnauthorizedException("Kinopub: нужен вход.");

        JsonElement root;
        try
        {
            // Без nolinks: файлы серий приходят в той же карточке. В следующей версии API ссылки уйдут
            // только в media-links — тогда для фильма ниже есть запасной путь.
            root = await GetAsync(context.Credential, $"v1/items/{localId}", [], cancellationToken).ConfigureAwait(false);
        }
        catch (KeyNotFoundException)
        {
            return null;
        }

        var details = KinopubMapper.ParseItem(root);
        if (details is { Seasons.Count: 0, Streams.Count: 0 } && KinopubMapper.SingleVideoMediaId(root) is { } mediaId)
        {
            var links = await GetAsync(context.Credential, "v1/items/media-links", [("mid", mediaId)], cancellationToken).ConfigureAwait(false);
            details = details with { Streams = KinopubMapper.Streams(links) };
        }
        return details;
    }

    /// <inheritdoc />
    public async Task<LinkStart> BeginLinkAsync(DeviceInfo device, CancellationToken cancellationToken)
    {
        EnsureClient();
        var root = await _api.DeviceCodeAsync(cancellationToken).ConfigureAwait(false);
        var code = root.Str("code") ?? throw new ModuleUpstreamException("Kinopub: нет code.");
        var userCode = root.Str("user_code") ?? throw new ModuleUpstreamException("Kinopub: нет user_code.");
        var state = JsonSerializer.Serialize(new LinkState(code, device.Model ?? device.Platform, device.Os));
        return new LinkStart(
            userCode,
            root.Str("verification_uri") ?? _options.VerificationUrl,
            TimeSpan.FromSeconds(Math.Clamp(root.Int("interval") ?? 5, 2, 30)),
            TimeSpan.FromSeconds(Math.Clamp(root.Int("expires_in") ?? 600, 60, 1800)),
            state);
    }

    /// <inheritdoc />
    public async Task<LinkPoll> PollLinkAsync(string linkState, CancellationToken cancellationToken)
    {
        LinkState? state;
        try { state = JsonSerializer.Deserialize<LinkState>(linkState); }
        catch (JsonException) { state = null; }
        if (state?.Code is not { Length: > 0 }) return new LinkPoll(LinkStatus.Expired);

        var poll = await _api.DeviceTokenAsync(state.Code, cancellationToken).ConfigureAwait(false);
        if (poll.Tokens is { } tokens)
        {
            var sessionId = await _sessions.CreateAsync(tokens, cancellationToken).ConfigureAwait(false);
            await _api.NotifyDeviceAsync(tokens.AccessToken, new DeviceInfo(state.Hardware, null, state.Software), cancellationToken).ConfigureAwait(false);
            return new LinkPoll(LinkStatus.Authorized, sessionId);
        }
        return poll.Error switch
        {
            "authorization_pending" or "slow_down" => LinkPoll.Pending,
            "access_denied" => new LinkPoll(LinkStatus.Denied),
            _ => new LinkPoll(LinkStatus.Expired), // expired_token, invalid_grant, … — TODO: verify live
        };
    }

    /// <summary>Запрос с access_token сессии; на 401 — одно обновление токена и повтор.</summary>
    private async Task<JsonElement> GetAsync(string sessionId, string path, IEnumerable<(string, string?)> query, CancellationToken ct)
    {
        var list = query.ToList();
        var token = await _sessions.GetAccessTokenAsync(sessionId, forceRefresh: false, ct).ConfigureAwait(false);
        try
        {
            return await _api.GetAsync(path, list, token, ct).ConfigureAwait(false);
        }
        catch (ModuleUnauthorizedException)
        {
            token = await _sessions.GetAccessTokenAsync(sessionId, forceRefresh: true, ct).ConfigureAwait(false);
            return await _api.GetAsync(path, list, token, ct).ConfigureAwait(false);
        }
    }

    private void EnsureClient()
    {
        if (string.IsNullOrEmpty(_options.ClientId) || string.IsNullOrEmpty(_options.ClientSecret))
            throw new ModuleUpstreamException("Kinopub: не заданы KTV_KINOPUB_CLIENT_ID / KTV_KINOPUB_CLIENT_SECRET.");
    }

    private string PerPage => _options.PerPage.ToString(CultureInfo.InvariantCulture);

    private static string Page(int page) => page.ToString(CultureInfo.InvariantCulture);

    private sealed record LinkState(string Code, string? Hardware, string? Software);
}
