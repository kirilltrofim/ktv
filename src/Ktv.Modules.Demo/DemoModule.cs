using Ktv.Modules.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Ktv.Modules.Demo;

/// <summary>
/// Демо-модуль (<c>demo</c>): детерминированные вымышленные данные, тестовые потоки Mux и картинки picsum.photos —
/// те же, что в эталонном сервере Reelo (docs/spec/server.mjs). Без входа.
/// </summary>
public sealed class DemoModule : IKtvModule
{
    /// <summary>Ключ модуля.</summary>
    public const string ModuleKey = "demo";

    private const string TestHls = "https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8";
    private const string TestHls2 = "https://test-streams.mux.dev/test_001/stream.m3u8";
    private const int PageSize = 20;

    private static readonly string[] Genres = ["Драма", "Комедия", "Фантастика", "Триллер", "Приключения"];

    private static readonly IReadOnlyList<ContentCard> Films = Enumerable.Range(1, 45).Select(i => new ContentCard
    {
        LocalId = $"film-{i}",
        Kind = ContentKind.Movie,
        Title = $"Демо-фильм {i}",
        OriginalTitle = $"Demo Film {i}",
        Year = 2000 + (i % 26),
        Genres = [Genres[i % Genres.Length]],
        Countries = ["Россия"],
        Description = "Вымышленный фильм для проверки плагина KTV в Reelo. Видео — тестовый поток Mux.",
        PosterUrl = $"https://picsum.photos/seed/ktvfilm{i}/500/750",
        BackdropUrl = $"https://picsum.photos/seed/ktvbd{i}/1280/720",
        KinopoiskRating = 5 + (i % 50) / 10.0,
    }).ToList();

    private static readonly IReadOnlyList<ContentCard> Shows = Enumerable.Range(1, 12).Select(i => new ContentCard
    {
        LocalId = $"show-{i}",
        Kind = ContentKind.Serial,
        Title = $"Демо-сериал {i}",
        Year = 2015 + (i % 10),
        Genres = [Genres[(i + 2) % Genres.Length]],
        Description = "Вымышленный сериал для проверки плагина KTV в Reelo.",
        PosterUrl = $"https://picsum.photos/seed/ktvshow{i}/500/750",
        BackdropUrl = $"https://picsum.photos/seed/ktvshowbd{i}/1280/720",
    }).ToList();

    private static readonly AudioTrack Dub = new("dub", "Дубляж", "ru");
    private static readonly AudioTrack Original = new("orig", "Оригинал", "en");

    /// <inheritdoc />
    public string Key => ModuleKey;

    /// <inheritdoc />
    public string DisplayName => "Демо";

    /// <inheritdoc />
    public ModuleCapabilities Capabilities { get; } = new(Search: true, Link: false, FreshStreams: false);

    /// <inheritdoc />
    public IReadOnlyList<RowDefinition> GetRows() =>
    [
        new("new", "Демо: новинки", HomeSlot.Movies),
        new("series", "Демо: сериалы", HomeSlot.Series),
    ];

    /// <inheritdoc />
    public IReadOnlyList<SectionDefinition> GetSections() =>
    [
        new("movies", "Демо: фильмы", ContentKind.Movie, SectionIcon.Movies),
        new("series", "Демо: сериалы", ContentKind.Serial, SectionIcon.Series),
    ];

    /// <inheritdoc />
    public Task<ContentPage> GetRowItemsAsync(string rowId, ModuleContext context, CancellationToken cancellationToken) =>
        Task.FromResult(rowId switch
        {
            "new" => new ContentPage(Films.Take(12).ToList(), false),
            "series" => new ContentPage(Shows.ToList(), false),
            _ => ContentPage.Empty,
        });

    /// <inheritdoc />
    public Task<ContentPage> GetCatalogAsync(string sectionId, IReadOnlyDictionary<string, string> filters, int page, ModuleContext context, CancellationToken cancellationToken) =>
        Task.FromResult(sectionId switch
        {
            "movies" => Page(Films, page),
            "series" => Page(Shows, page),
            _ => ContentPage.Empty,
        });

    /// <inheritdoc />
    public Task<ContentPage> SearchAsync(string query, int page, ModuleContext context, CancellationToken cancellationToken) =>
        Task.FromResult(Page(Films.Concat(Shows).Where(x => x.Title.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList(), page));

    /// <inheritdoc />
    public Task<ContentDetails?> GetItemAsync(string localId, ModuleContext context, CancellationToken cancellationToken)
    {
        if (Films.FirstOrDefault(f => f.LocalId == localId) is { } film)
        {
            return Task.FromResult<ContentDetails?>(Details(film) with
            {
                DurationSeconds = 596,
                Streams =
                [
                    new MediaStream(TestHls, StreamFormat.Hls, 1080) { Audio = Dub },
                    new MediaStream(TestHls, StreamFormat.Hls, 720) { Audio = Dub },
                    new MediaStream(TestHls2, StreamFormat.Hls, 720) { Audio = Original },
                ],
            });
        }
        if (Shows.FirstOrDefault(s => s.LocalId == localId) is { } show)
        {
            return Task.FromResult<ContentDetails?>(Details(show) with
            {
                Seasons = [.. Enumerable.Range(1, 2).Select(s => new Season(s, $"Сезон {s}",
                    [.. Enumerable.Range(1, 6).Select(e => new Episode(e, $"Серия {e}",
                    [
                        new MediaStream(TestHls, StreamFormat.Hls, 720) { Audio = Dub },
                        new MediaStream(TestHls2, StreamFormat.Hls, 720) { Audio = Original },
                    ]) { DurationSeconds = 596 })]))],
            });
        }
        return Task.FromResult<ContentDetails?>(null);
    }

    /// <inheritdoc />
    public Task<LinkStart> BeginLinkAsync(DeviceInfo device, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Демо-модуль без входа.");

    /// <inheritdoc />
    public Task<LinkPoll> PollLinkAsync(string linkState, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Демо-модуль без входа.");

    private static ContentDetails Details(ContentCard c) => new()
    {
        LocalId = c.LocalId,
        Kind = c.Kind,
        Title = c.Title,
        OriginalTitle = c.OriginalTitle,
        Year = c.Year,
        Genres = c.Genres,
        Countries = c.Countries,
        Description = c.Description,
        PosterUrl = c.PosterUrl,
        BackdropUrl = c.BackdropUrl,
        KinopoiskRating = c.KinopoiskRating,
        Directors = [new Person("Имя режиссёра")],
        Cast = [new Person("Имя актёра", "Главная роль")],
    };

    private static ContentPage Page(IReadOnlyList<ContentCard> all, int page) =>
        new(all.Skip((page - 1) * PageSize).Take(PageSize).ToList(), page * PageSize < all.Count);
}

/// <summary>Регистрация демо-модуля.</summary>
public static class DemoServiceCollectionExtensions
{
    /// <summary>Подключить демо-модуль (<c>demo</c>).</summary>
    public static IServiceCollection AddDemoModule(this IServiceCollection services) =>
        services.AddSingleton<IKtvModule, DemoModule>();
}
