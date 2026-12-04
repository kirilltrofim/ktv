using System.Globalization;
using System.Text.Json;
using Ktv.Modules.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Ktv.Modules.Filmix;

/// <summary>Модуль Filmix (<c>fmx</c>). Каталог работает и без входа (гость, до 480p) — это нужно для проверки Reelo перед установкой.</summary>
public sealed class FilmixModule : IKtvModule
{
    /// <summary>Ключ модуля.</summary>
    public const string ModuleKey = "fmx";

    /// <summary>Пост, из которого go-filmix берёт свежий livehash.</summary>
    internal const string LivehashPostId = "171042";

    private static readonly FilterDefinition SortFilter = new(FilterKey.Sort, "Сортировка",
    [
        new FilterOption("date", "Последние поступления"),
        new FilterOption("year", "По году выхода"),
        new FilterOption("rating", "По популярности"),
    ]);

    private static readonly Dictionary<string, (string Filter, ContentKind Kind)> SectionMap = new()
    {
        ["movies"] = ("s0", ContentKind.Movie),
        ["series"] = ("s7", ContentKind.Serial),
        ["cartoons"] = ("s14", ContentKind.Movie),
        ["cartoon-series"] = ("s93", ContentKind.Serial),
    };

    private static readonly Dictionary<string, (string Filter, string OrderBy, ContentKind Kind)> RowMap = new()
    {
        ["new-movies"] = ("s0", "date", ContentKind.Movie),
        ["new-series"] = ("s7", "date", ContentKind.Serial),
        ["popular-movies"] = ("s0", "rating", ContentKind.Movie),
        ["popular-series"] = ("s7", "rating", ContentKind.Serial),
    };

    private readonly FilmixApi _api;
    private readonly IMemoryCache _cache;
    private readonly FilmixOptions _options;

    internal FilmixModule(FilmixApi api, IMemoryCache cache, IOptions<FilmixOptions> options)
    {
        _api = api;
        _cache = cache;
        _options = options.Value;
    }

    /// <inheritdoc />
    public string Key => ModuleKey;

    /// <inheritdoc />
    public string DisplayName => "Filmix";

    /// <inheritdoc />
    public ModuleCapabilities Capabilities { get; } = new(Search: true, Link: true, FreshStreams: true);

    /// <inheritdoc />
    public IReadOnlyList<RowDefinition> GetRows() =>
    [
        new("new-movies", "Новинки фильмов", HomeSlot.Movies),
        new("new-series", "Новинки сериалов", HomeSlot.Series),
        new("popular-movies", "Популярные фильмы", HomeSlot.Popular),
        new("popular-series", "Популярные сериалы"),
    ];

    /// <inheritdoc />
    public IReadOnlyList<SectionDefinition> GetSections() =>
    [
        new("movies", "Фильмы", ContentKind.Movie, SectionIcon.Movies) { Filters = [SortFilter] },
        new("series", "Сериалы", ContentKind.Serial, SectionIcon.Series) { Filters = [SortFilter] },
        new("cartoons", "Мультфильмы", ContentKind.Movie, SectionIcon.Cartoons) { Filters = [SortFilter] },
        new("cartoon-series", "Мультсериалы", ContentKind.Serial, SectionIcon.Cartoons) { Filters = [SortFilter] },
    ];

    /// <inheritdoc />
    public async Task<ContentPage> GetRowItemsAsync(string rowId, ModuleContext context, CancellationToken cancellationToken)
    {
        if (!RowMap.TryGetValue(rowId, out var row)) return ContentPage.Empty;
        var page = await CatalogAsync(row.Filter, row.OrderBy, 1, row.Kind, context, cancellationToken).ConfigureAwait(false);
        return page with { HasNext = false };
    }

    /// <inheritdoc />
    public Task<ContentPage> GetCatalogAsync(string sectionId, IReadOnlyDictionary<string, string> filters, int page, ModuleContext context, CancellationToken cancellationToken)
    {
        if (!SectionMap.TryGetValue(sectionId, out var section)) return Task.FromResult(ContentPage.Empty);
        var orderBy = filters.TryGetValue("sort", out var sort) ? sort : "date";
        return CatalogAsync(section.Filter, orderBy, page, section.Kind, context, cancellationToken);
    }

    /// <summary>
    /// <c>catalog?page=N&amp;filter=sX&amp;orderby=...&amp;orderdir=desc</c>. Каталог не персональный → общий кэш на 10 минут.
    /// // TODO: verify live — размер страницы; пока «есть следующая», если страница не пустая.
    /// </summary>
    private async Task<ContentPage> CatalogAsync(string filter, string orderBy, int page, ContentKind kind, ModuleContext context, CancellationToken ct)
    {
        var key = $"fmx:catalog:{filter}:{orderBy}:{page}";
        if (_cache.TryGetValue(key, out ContentPage? cached) && cached is not null) return cached;
        var (device, apiBase) = Device(context);
        var root = await _api.GetAsync("catalog",
        [
            new("page", page.ToString(CultureInfo.InvariantCulture)),
            new("filter", filter),
            new("orderby", orderBy),
            new("orderdir", "desc"),
        ], device, apiBase, ct).ConfigureAwait(false);
        var cards = FilmixMapper.ParseCards(root, kind);
        var result = new ContentPage(cards, cards.Count > 0);
        _cache.Set(key, result, TimeSpan.FromMinutes(10));
        return result;
    }

    /// <inheritdoc />
    public async Task<ContentPage> SearchAsync(string query, int page, ModuleContext context, CancellationToken cancellationToken)
    {
        var (device, apiBase) = Device(context);
        var root = await _api.GetAsync("search",
        [
            new("story", query),
            new("page", page.ToString(CultureInfo.InvariantCulture)),
        ], device, apiBase, cancellationToken).ConfigureAwait(false);
        var cards = FilmixMapper.ParseCards(root, null);
        // TODO: verify live — пагинация поиска; пока «есть следующая», если страница не пустая.
        return new ContentPage(cards, cards.Count > 0);
    }

    /// <inheritdoc />
    public async Task<ContentDetails?> GetItemAsync(string localId, ModuleContext context, CancellationToken cancellationToken)
    {
        if (localId.Length == 0 || !localId.All(char.IsAsciiDigit)) return null;
        var credential = FilmixCredential.Parse(context.Credential);
        var (device, apiBase) = Device(context);

        // Пост может зависеть от аккаунта (ссылки по тарифу) → кэш по хэшу токена, коротко. // TODO: verify live
        var postKey = $"fmx:post:{localId}:{credential?.CacheKey ?? "guest"}";
        if (!_cache.TryGetValue(postKey, out JsonElement post))
        {
            try
            {
                post = await _api.GetAsync($"post/{localId}", [], device, apiBase, cancellationToken).ConfigureAwait(false);
            }
            catch (FilmixApiException ex) when (ex.Code is 404)
            {
                return null;
            }
            _cache.Set(postKey, post, TimeSpan.FromMinutes(5));
        }

        var capTask = QualityCapAsync(credential, cancellationToken);
        var livehashTask = LivehashAsync(device, apiBase, cancellationToken);
        await Task.WhenAll(capTask, livehashTask).ConfigureAwait(false);
        return FilmixMapper.ParsePost(post, localId, capTask.Result, _options.QualitiesPerVoice, livehashTask.Result);
    }

    /// <summary>Потолок качества по тарифу, кэш 10 минут по хэшу токена.</summary>
    private async Task<int> QualityCapAsync(FilmixCredential? credential, CancellationToken ct)
    {
        if (credential is null) return 480;
        var key = $"fmx:cap:{credential.CacheKey}";
        if (_cache.TryGetValue(key, out int cap)) return cap;
        var profile = await _api.GetAsync("user_profile", [], new FilmixDevice(credential.DeviceId, credential.Token), credential.ApiBase, ct).ConfigureAwait(false);
        cap = FilmixMapper.QualityCap(profile);
        _cache.Set(key, cap, TimeSpan.FromMinutes(10));
        return cap;
    }

    /// <summary>Свежий livehash CDN (из эталонного поста), кэш 2 часа. Не достали — ссылки как есть.</summary>
    private async Task<string?> LivehashAsync(FilmixDevice device, string? apiBase, CancellationToken ct)
    {
        const string key = "fmx:livehash";
        if (_cache.TryGetValue(key, out string? hash)) return hash;
        try
        {
            var post = await _api.GetAsync($"post/{LivehashPostId}", [], device, apiBase, ct).ConfigureAwait(false);
            hash = FilmixMapper.ExtractLivehash(post);
        }
        catch (ModuleUpstreamException)
        {
            hash = null;
        }
        catch (TimeoutException)
        {
            hash = null;
        }
        _cache.Set(key, hash, hash is null ? TimeSpan.FromMinutes(5) : TimeSpan.FromHours(2));
        return hash;
    }

    /// <inheritdoc />
    public async Task<LinkStart> BeginLinkAsync(DeviceInfo device, CancellationToken cancellationToken)
    {
        var devId = FilmixDevice.NewDeviceId();
        var apiBase = await _api.ResolveHostAsync(cancellationToken).ConfigureAwait(false);
        var root = await _api.GetAsync("token_request", [], new FilmixDevice(devId, null), apiBase, cancellationToken).ConfigureAwait(false);

        // Клиенты расходятся: go-filmix читает { user_code, user_dev_token }, Lampa — { status, code, user_code } (code = токен).
        // TODO: verify live
        var userCode = root.Str("user_code") ?? throw new ModuleUpstreamException("Filmix token_request: нет user_code.");
        var token = root.Str("user_dev_token") ?? root.Str("code") ?? throw new ModuleUpstreamException("Filmix token_request: нет токена.");
        var state = new FilmixCredential(devId, token, apiBase).Serialize();
        return new LinkStart(userCode, $"{_options.Site.TrimEnd('/')}/consoles", TimeSpan.FromSeconds(5), _options.LinkLifetime, state);
    }

    /// <summary>
    /// Активирован ли код: <c>user_profile</c> с выданным токеном возвращает <c>user_data.login</c> (способ Lampa).
    /// // TODO: verify live — альтернатива go-filmix: повторный token_request и смена токена.
    /// </summary>
    public async Task<LinkPoll> PollLinkAsync(string linkState, CancellationToken cancellationToken)
    {
        var credential = FilmixCredential.Parse(linkState);
        if (credential is null) return new LinkPoll(LinkStatus.Expired);
        try
        {
            var profile = await _api.GetAsync("user_profile", [], new FilmixDevice(credential.DeviceId, credential.Token), credential.ApiBase, cancellationToken).ConfigureAwait(false);
            var user = profile.Prop("user_data") ?? profile;
            return user.Str("login") is not null
                ? new LinkPoll(LinkStatus.Authorized, credential.Serialize())
                : LinkPoll.Pending;
        }
        catch (Exception ex) when (ex is ModuleUpstreamException or ModuleUnauthorizedException or TimeoutException)
        {
            return LinkPoll.Pending; // до активации API может отвечать ошибкой — это ещё «ждём»
        }
    }

    private (FilmixDevice Device, string? ApiBase) Device(ModuleContext context)
    {
        var c = FilmixCredential.Parse(context.Credential);
        return c is null ? (new FilmixDevice(_api.GuestDeviceId, null), null) : (new FilmixDevice(c.DeviceId, c.Token), c.ApiBase);
    }
}
