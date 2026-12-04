using Ktv.Core.Ids;
using Ktv.Core.Reelo;
using Ktv.Modules.Abstractions;
using Microsoft.Extensions.Options;

namespace Ktv.Core.Catalog;

/// <summary>Сборка манифеста из модулей. Адреса — <see cref="Routes"/>.</summary>
public sealed class ManifestBuilder(ModuleRegistry registry, IOptions<KtvOptions> options)
{
    private KtvOptions O => options.Value;

    /// <summary>Манифест <c>reeloPlugin: 2</c>.</summary>
    public ManifestV2 BuildV2()
    {
        var (rows, sections) = Collect();
        return new ManifestV2
        {
            Id = O.Id,
            Name = O.Name,
            Description = O.Description,
            Version = O.Version,
            Author = O.Author,
            Homepage = O.Homepage,
            Icon = Url(Routes.Icon),
            Ttl = Math.Clamp(O.Ttl, 300, 86400),
            Kind = O.Primary && sections.Count > 0 ? "content-source" : "extension",
            Auth = AuthDto(),
            Capabilities = new CapabilitiesDto
            {
                Catalog = new CatalogCapabilityDto
                {
                    PrimaryCandidate = O.Primary && sections.Count > 0,
                    Rows = rows,
                    Sections = sections,
                    Search = SearchUrl(),
                    Item = Url(Routes.ItemTemplate),
                    FreshStreams = registry.Modules.Any(m => m.Capabilities.FreshStreams) ? true : null,
                },
            },
        };
    }

    /// <summary>Запасной манифест <c>reeloSource: 1</c> с теми же адресами.</summary>
    public ManifestV1 BuildV1()
    {
        var (rows, sections) = Collect();
        return new ManifestV1
        {
            Id = O.Id,
            Name = O.Name,
            Version = O.Version,
            Homepage = O.Homepage,
            Icon = Url(Routes.Icon),
            Ttl = Math.Clamp(O.Ttl, 300, 86400),
            Kind = O.Primary && sections.Count > 0 ? "content-source" : "extension",
            Rows = rows,
            Catalog = sections,
            Search = SearchUrl(),
            Item = Url(Routes.ItemTemplate),
            FreshStreams = registry.Modules.Any(m => m.Capabilities.FreshStreams) ? true : null,
            Auth = AuthDto(),
        };
    }

    private AuthDto? AuthDto() =>
        O.EnableAuth && registry.LinkModule is not null ? new AuthDto(Url(Routes.AuthStart), Url(Routes.AuthPoll)) : null;

    private string? SearchUrl() =>
        O.EnableSearch && registry.Modules.Any(m => m.Capabilities.Search) ? Url(Routes.SearchTemplate) : null;

    /// <summary>Ряды и разделы всех модулей: по кругу, не больше 12 каждого.</summary>
    private (List<RowDto> Rows, List<SectionDto> Sections) Collect()
    {
        var rows = RoundRobin(registry.Modules.Select(m => m.GetRows().Select(r => (m, r))), ReeloLimits.Rows)
            .Select(x => new RowDto(KtvId.Compose(x.m.Key, x.r.Id), x.r.Title, Url(Routes.Row(KtvId.Compose(x.m.Key, x.r.Id))))
            {
                Home = HomeName(x.r.Home),
            })
            .ToList();
        var sections = RoundRobin(registry.Modules.Select(m => m.GetSections().Select(s => (m, s))), ReeloLimits.Sections)
            .Select(x =>
            {
                var id = KtvId.Compose(x.m.Key, x.s.Id);
                return new SectionDto(id, x.s.Title, Url(Routes.SectionTemplate(id)))
                {
                    Type = ReeloMapper.KindName(x.s.Kind),
                    Icon = IconName(x.s.Icon),
                    Filters = x.s.Filters.Count > 0 ? Url(Routes.Filters(id)) : null,
                };
            })
            .ToList();
        return (rows, sections);
    }

    private static IEnumerable<T> RoundRobin<T>(IEnumerable<IEnumerable<T>> sources, int limit)
    {
        var enumerators = sources.Select(s => s.GetEnumerator()).ToList();
        var taken = 0;
        try
        {
            while (enumerators.Count > 0 && taken < limit)
            {
                foreach (var e in enumerators.ToList())
                {
                    if (!e.MoveNext()) { enumerators.Remove(e); continue; }
                    yield return e.Current;
                    if (++taken == limit) yield break;
                }
            }
        }
        finally
        {
            foreach (var e in enumerators) e.Dispose();
        }
    }

    /// <summary>Абсолютный адрес от <see cref="KtvOptions.PublicUrl"/> или относительный.</summary>
    public string Url(string relative) =>
        string.IsNullOrWhiteSpace(O.PublicUrl) ? relative : $"{O.PublicUrl.TrimEnd('/')}/{relative}";

    private static string? HomeName(HomeSlot slot) => slot switch
    {
        HomeSlot.Movies => "movies",
        HomeSlot.Series => "series",
        HomeSlot.Popular => "popular",
        HomeSlot.TopRated => "topRated",
        _ => null,
    };

    private static string? IconName(SectionIcon icon) => icon switch
    {
        SectionIcon.Movies => "movies",
        SectionIcon.Series => "series",
        SectionIcon.Cartoons => "cartoons",
        SectionIcon.Video => "video",
        _ => null,
    };
}

/// <summary>
/// Адреса плагина относительно манифеста (без ведущего «/», чтобы плагин работал и под префиксом пути, и как статика).
/// Расширение <c>.json</c> — чтобы те же пути можно было отдать статическим хостингом (GitHub Pages).
/// </summary>
public static class Routes
{
    /// <summary>Манифест v2.</summary>
    public const string Manifest = "manifest.json";
    /// <summary>Манифест v1.</summary>
    public const string ManifestV1 = "manifest.v1.json";
    /// <summary>Иконка.</summary>
    public const string Icon = "icon.png";
    /// <summary>Шаблон карточки.</summary>
    public const string ItemTemplate = "item/{id}.json";
    /// <summary>Шаблон поиска.</summary>
    public const string SearchTemplate = "search.json?q={query}&page={page}";
    /// <summary>Начало входа.</summary>
    public const string AuthStart = "auth/start";
    /// <summary>Опрос входа.</summary>
    public const string AuthPoll = "auth/poll";

    /// <summary>Ряд.</summary>
    public static string Row(string rowId) => $"rows/{rowId}.json";
    /// <summary>Шаблон раздела.</summary>
    public static string SectionTemplate(string sectionId) => $"catalog/{sectionId}/{{page}}.json";
    /// <summary>Страница раздела.</summary>
    public static string Section(string sectionId, int page) => $"catalog/{sectionId}/{page}.json";
    /// <summary>Справочник фильтров.</summary>
    public static string Filters(string sectionId) => $"catalog/{sectionId}/filters.json";
    /// <summary>Карточка.</summary>
    public static string Item(string id) => $"item/{id}.json";
}
