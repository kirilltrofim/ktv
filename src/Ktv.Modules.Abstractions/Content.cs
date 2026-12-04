namespace Ktv.Modules.Abstractions;

/// <summary>Тип контента.</summary>
public enum ContentKind
{
    /// <summary>Фильм.</summary>
    Movie,
    /// <summary>Сериал.</summary>
    Serial,
    /// <summary>Прочее.</summary>
    Other,
}

/// <summary>Карточка в списке. Без потоков.</summary>
public record ContentCard
{
    /// <summary>Локальный id внутри модуля (без префикса модуля).</summary>
    public required string LocalId { get; init; }
    /// <summary>Тип.</summary>
    public required ContentKind Kind { get; init; }
    /// <summary>Название.</summary>
    public required string Title { get; init; }
    /// <summary>Оригинальное название.</summary>
    public string? OriginalTitle { get; init; }
    /// <summary>Год.</summary>
    public int? Year { get; init; }
    /// <summary>Постер 2:3.</summary>
    public string? PosterUrl { get; init; }
    /// <summary>Фон 16:9.</summary>
    public string? BackdropUrl { get; init; }
    /// <summary>Описание.</summary>
    public string? Description { get; init; }
    /// <summary>Жанры.</summary>
    public IReadOnlyList<string> Genres { get; init; } = [];
    /// <summary>Страны.</summary>
    public IReadOnlyList<string> Countries { get; init; } = [];
    /// <summary>Рейтинг КиноПоиска 0..10.</summary>
    public double? KinopoiskRating { get; init; }
    /// <summary>Рейтинг IMDb 0..10.</summary>
    public double? ImdbRating { get; init; }
    /// <summary>IMDb id (<c>tt1234567</c>).</summary>
    public string? ImdbId { get; init; }
    /// <summary>Метка качества (<c>4K</c>, <c>1080p</c>).</summary>
    public string? Quality { get; init; }
    /// <summary>Возрастной рейтинг (<c>16</c>).</summary>
    public int? Age { get; init; }
    /// <summary>Режиссёры.</summary>
    public IReadOnlyList<Person> Directors { get; init; } = [];
    /// <summary>Актёры.</summary>
    public IReadOnlyList<Person> Cast { get; init; } = [];
}

/// <summary>Персона.</summary>
/// <param name="Name">Имя.</param>
/// <param name="Role">Роль.</param>
/// <param name="PhotoUrl">Фото.</param>
public sealed record Person(string Name, string? Role = null, string? PhotoUrl = null);

/// <summary>Полная карточка: фильм с потоками или сериал с сезонами.</summary>
public sealed record ContentDetails : ContentCard
{
    /// <summary>Потоки фильма.</summary>
    public IReadOnlyList<MediaStream> Streams { get; init; } = [];
    /// <summary>Сезоны сериала.</summary>
    public IReadOnlyList<Season> Seasons { get; init; } = [];
    /// <summary>Длительность в секундах.</summary>
    public int? DurationSeconds { get; init; }
}

/// <summary>Сезон.</summary>
/// <param name="Number">Номер 0..999.</param>
/// <param name="Title">Название.</param>
/// <param name="Episodes">Серии.</param>
public sealed record Season(int Number, string? Title, IReadOnlyList<Episode> Episodes);

/// <summary>Серия.</summary>
/// <param name="Number">Номер 0..9999.</param>
/// <param name="Title">Название.</param>
/// <param name="Streams">Потоки.</param>
public sealed record Episode(int Number, string? Title, IReadOnlyList<MediaStream> Streams)
{
    /// <summary>Описание.</summary>
    public string? Description { get; init; }
    /// <summary>Длительность, секунды.</summary>
    public int? DurationSeconds { get; init; }
    /// <summary>Кадр.</summary>
    public string? ThumbnailUrl { get; init; }
}

/// <summary>Формат потока.</summary>
public enum StreamFormat
{
    /// <summary>HLS.</summary>
    Hls,
    /// <summary>MP4.</summary>
    Mp4,
    /// <summary>MKV.</summary>
    Mkv,
    /// <summary>WebM.</summary>
    Webm,
    /// <summary>MPEG-TS.</summary>
    MpegTs,
}

/// <summary>Поток.</summary>
/// <param name="Url">Адрес.</param>
/// <param name="Format">Формат.</param>
/// <param name="Height">Высота кадра (качество), если известна.</param>
public sealed record MediaStream(string Url, StreamFormat Format, int? Height)
{
    /// <summary>Подпись (<c>1080p</c>).</summary>
    public string? Label { get; init; }
    /// <summary>Озвучка, если поток привязан к ней.</summary>
    public AudioTrack? Audio { get; init; }
}

/// <summary>Озвучка / аудиодорожка.</summary>
/// <param name="Id">Стабильный id.</param>
/// <param name="Label">Название.</param>
/// <param name="Lang">Язык (ISO 639-1).</param>
public sealed record AudioTrack(string Id, string Label, string? Lang);

/// <summary>Страница списка.</summary>
/// <param name="Items">Элементы.</param>
/// <param name="HasNext">Есть ли следующая страница.</param>
public sealed record ContentPage(IReadOnlyList<ContentCard> Items, bool HasNext)
{
    /// <summary>Пустая страница.</summary>
    public static ContentPage Empty { get; } = new([], false);
}
