using Ktv.Core.Ids;
using Ktv.Core.Reelo;
using Ktv.Core.Security;
using Ktv.Modules.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ktv.Core.Catalog;

/// <summary>
/// Фасад над модулями для эндпоинтов Reelo: разбор id, маршрутизация в модуль, маппинг в DTO,
/// агрегация (поиск — параллельно с общим таймаутом и частичными результатами).
/// </summary>
public sealed partial class KtvCatalog(
    ModuleRegistry registry,
    ReeloTokens tokens,
    IOptions<KtvOptions> options,
    ILogger<KtvCatalog> logger)
{
    /// <summary>Ряд главной.</summary>
    public async Task<ListResponse> GetRowAsync(string rowId, RequestContext ctx, CancellationToken ct)
    {
        var (module, localId) = Resolve(rowId);
        if (module.GetRows().All(r => r.Id != localId)) throw new KtvNotFoundException($"Ряд '{rowId}' не найден.");
        var page = await module.GetRowItemsAsync(localId, ctx.For(module), ct).ConfigureAwait(false);
        return ReeloMapper.ToList(module.Key, page with { HasNext = false });
    }

    /// <summary>Страница раздела с фильтрами.</summary>
    public async Task<ListResponse> GetSectionAsync(string sectionId, int page, IReadOnlyDictionary<string, string> query, RequestContext ctx, CancellationToken ct)
    {
        if (page is < 1 or > ReeloLimits.MaxPage) throw new KtvBadRequestException($"Страница {page} вне 1..{ReeloLimits.MaxPage}.");
        var (module, section) = ResolveSection(sectionId);
        var filters = SelectFilters(section, query);
        var result = await module.GetCatalogAsync(section.Id, filters, page, ctx.For(module), ct).ConfigureAwait(false);
        return ReeloMapper.ToList(module.Key, page == ReeloLimits.MaxPage ? result with { HasNext = false } : result);
    }

    /// <summary>Справочник фильтров раздела.</summary>
    public FiltersResponse GetFilters(string sectionId)
    {
        var (_, section) = ResolveSection(sectionId);
        return new FiltersResponse(section.Filters
            .DistinctBy(f => f.Key)
            .Take(ReeloLimits.FilterDefinitions)
            .Select(f => new FilterDto(FilterKeyName(f.Key), ReeloMapper.Trim(f.Title, 60)!,
                f.Options.Take(ReeloLimits.FilterOptions).Select(o => new OptionDto(o.Id, ReeloMapper.Trim(o.Title, 100)!)).ToList()))
            .ToList());
    }

    /// <summary>Поиск по всем модулям с поиском.</summary>
    public async Task<ListResponse> SearchAsync(string? query, int page, RequestContext ctx, CancellationToken ct)
    {
        query = query?.Trim();
        if (string.IsNullOrEmpty(query)) return new ListResponse([], false);
        if (query.Length > ReeloLimits.QueryLength) query = query[..ReeloLimits.QueryLength];
        if (page is < 1 or > ReeloLimits.MaxPage) throw new KtvBadRequestException($"Страница {page} вне 1..{ReeloLimits.MaxPage}.");

        var modules = registry.Modules.Where(m => m.Capabilities.Search).ToList();
        if (modules.Count == 0) throw new KtvNotFoundException("Поиск не поддерживается.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(options.Value.SearchTimeout);
        var tasks = modules.Select(async m =>
        {
            try
            {
                return (m, Page: await m.SearchAsync(query, page, ctx.For(m), timeout.Token).ConfigureAwait(false), Error: (Exception?)null);
            }
            catch (Exception ex) when (ex is not ModuleUnauthorizedException && !ct.IsCancellationRequested)
            {
                LogSearchFailed(logger, m.Key, ex.GetType().Name);
                return (m, Page: (ContentPage?)null, Error: ex);
            }
        }).ToList();
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        var ok = results.Where(r => r.Page is not null).ToList();
        if (ok.Count == 0)
        {
            var first = results[0].Error!;
            throw first is OperationCanceledException ? new TimeoutException("Поиск не уложился в срок.", first) : first;
        }

        // Чередуем результаты модулей, чтобы ни один не вытеснил остальные.
        var lists = ok.Select(r => ReeloMapper.ToList(r.m.Key, r.Page!)).ToList();
        var merged = new List<ItemDto>();
        for (var i = 0; merged.Count < ReeloLimits.PageItems && lists.Any(l => i < l.Items.Count); i++)
            foreach (var l in lists)
                if (i < l.Items.Count && merged.Count < ReeloLimits.PageItems) merged.Add(l.Items[i]);
        return new ListResponse(merged, lists.Any(l => l.HasNext));
    }

    /// <summary>Полная карточка.</summary>
    public async Task<ItemDto> GetItemAsync(string id, RequestContext ctx, CancellationToken ct)
    {
        var (module, localId) = Resolve(id);
        var details = await module.GetItemAsync(localId, ctx.For(module), ct).ConfigureAwait(false)
            ?? throw new KtvNotFoundException($"Элемент '{id}' не найден.");
        if (details.LocalId != localId) details = details with { LocalId = localId };
        return ReeloMapper.ToItem(module.Key, details);
    }

    /// <summary>Начать вход.</summary>
    public async Task<AuthStartResponse> StartLinkAsync(DeviceInfo device, CancellationToken ct)
    {
        var module = registry.LinkModule ?? throw new KtvNotFoundException("Вход не поддерживается.");
        var start = await module.BeginLinkAsync(device, ct).ConfigureAwait(false);
        var expires = TimeSpan.FromSeconds(Math.Clamp(start.ExpiresIn.TotalSeconds, 60, ReeloLimits.AuthExpiresInMax));
        var session = tokens.SealLink(module.Key, start.State, expires);
        if (session.Length > ReeloLimits.SessionLength)
            throw new InvalidOperationException($"session {session.Length} > {ReeloLimits.SessionLength}: состояние модуля слишком большое.");
        return new AuthStartResponse(
            ReeloMapper.Trim(start.UserCode, ReeloLimits.CodeLength)!,
            start.VerificationUrl,
            (int)Math.Clamp(start.Interval.TotalSeconds, 2, 60),
            (int)expires.TotalSeconds,
            session);
    }

    /// <summary>Опрос входа.</summary>
    public async Task<AuthPollResponse> PollLinkAsync(string? session, CancellationToken ct)
    {
        var link = tokens.ReadLink(session);
        if (link is null || link.IsExpired) return new AuthPollResponse("expired");
        var module = registry.Find(link.ModuleKey);
        if (module is null) return new AuthPollResponse("expired");
        var poll = await module.PollLinkAsync(link.State, ct).ConfigureAwait(false);
        return poll.Status switch
        {
            LinkStatus.Authorized when poll.Credential is not null =>
                new AuthPollResponse("authorized") { Token = Issue(module.Key, poll.Credential) },
            LinkStatus.Denied => new AuthPollResponse("denied"),
            LinkStatus.Expired => new AuthPollResponse("expired"),
            _ => new AuthPollResponse("pending"),
        };
    }

    private string Issue(string moduleKey, string credential)
    {
        var token = tokens.Issue(new Dictionary<string, string> { [moduleKey] = credential });
        if (token.Length > ReeloLimits.TokenLength) throw new InvalidOperationException("Токен длиннее 4096 символов.");
        return token;
    }

    private (IKtvModule Module, string LocalId) Resolve(string id)
    {
        if (!KtvId.TryParse(id, out var key, out var localId)) throw new KtvNotFoundException($"Неверный id '{id}'.");
        var module = registry.Find(key) ?? throw new KtvNotFoundException($"Модуль '{key}' не подключён.");
        return (module, localId);
    }

    private (IKtvModule Module, SectionDefinition Section) ResolveSection(string sectionId)
    {
        var (module, localId) = Resolve(sectionId);
        var section = module.GetSections().FirstOrDefault(s => s.Id == localId)
            ?? throw new KtvNotFoundException($"Раздел '{sectionId}' не найден.");
        return (module, section);
    }

    /// <summary>Выбранные фильтры: только объявленные ключи; неизвестное значение — 400 (Reelo предложит сбросить фильтры).</summary>
    private static Dictionary<string, string> SelectFilters(SectionDefinition section, IReadOnlyDictionary<string, string> query)
    {
        var selected = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in section.Filters)
        {
            var key = FilterKeyName(f.Key);
            if (!query.TryGetValue(key, out var value) || string.IsNullOrEmpty(value)) continue;
            if (f.Options.All(o => o.Id != value)) throw new KtvBadRequestException($"Неизвестное значение фильтра {key}='{value}'.");
            selected[key] = value;
        }
        return selected;
    }

    /// <summary>Имя ключа фильтра по контракту.</summary>
    public static string FilterKeyName(FilterKey key) => key switch
    {
        FilterKey.Genre => "genre",
        FilterKey.Country => "country",
        FilterKey.Year => "year",
        FilterKey.MinRating => "minRating",
        FilterKey.MinKinopoiskRating => "minKinopoiskRating",
        FilterKey.MinImdbRating => "minImdbRating",
        _ => "sort",
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "search in module {Module} failed: {Error}")]
    private static partial void LogSearchFailed(ILogger logger, string module, string error);
}
