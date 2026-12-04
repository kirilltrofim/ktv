namespace Ktv.Core.Reelo;

/// <summary>Лимиты контракта Reelo (docs/reelo-contract.md §8, PLUGINS-V2.md §10).</summary>
public static class ReeloLimits
{
    /// <summary>Манифест, байт.</summary>
    public const int ManifestBytes = 256 * 1024;
    /// <summary>Любой список / ответ capability, байт.</summary>
    public const int ListBytes = 2 * 1024 * 1024;
    /// <summary>Справочник фильтров, байт.</summary>
    public const int FiltersBytes = 256 * 1024;
    /// <summary>Ряды в манифесте.</summary>
    public const int Rows = 12;
    /// <summary>Разделы в манифесте.</summary>
    public const int Sections = 12;
    /// <summary>Элементов на странице.</summary>
    public const int PageItems = 200;
    /// <summary>Максимальный номер страницы.</summary>
    public const int MaxPage = 100;
    /// <summary>Длина поискового запроса.</summary>
    public const int QueryLength = 100;
    /// <summary>Потоков у элемента/серии.</summary>
    public const int Streams = 16;
    /// <summary>Субтитров.</summary>
    public const int Subtitles = 12;
    /// <summary>Встроенных аудиодорожек.</summary>
    public const int Audios = 16;
    /// <summary>Сезонов.</summary>
    public const int Seasons = 60;
    /// <summary>Серий на элемент (всего).</summary>
    public const int Episodes = 400;
    /// <summary>Определений фильтров.</summary>
    public const int FilterDefinitions = 16;
    /// <summary>Опций в фильтре.</summary>
    public const int FilterOptions = 300;
    /// <summary>Полей настроек.</summary>
    public const int Settings = 12;
    /// <summary>Жанров.</summary>
    public const int Genres = 8;
    /// <summary>Длина жанра.</summary>
    public const int GenreLength = 40;
    /// <summary>Режиссёров.</summary>
    public const int Directors = 5;
    /// <summary>Актёров.</summary>
    public const int Cast = 16;
    /// <summary>Длина названия.</summary>
    public const int TitleLength = 120;
    /// <summary>Длина описания.</summary>
    public const int DescriptionLength = 2000;
    /// <summary>Длина <c>session</c> при входе.</summary>
    public const int SessionLength = 512;
    /// <summary>Длина токена.</summary>
    public const int TokenLength = 4096;
    /// <summary>Длина кода входа.</summary>
    public const int CodeLength = 32;
    /// <summary>Длина url входа.</summary>
    public const int AuthUrlLength = 300;
    /// <summary>Максимальный <c>expiresIn</c> входа, секунды.</summary>
    public const int AuthExpiresInMax = 1800;
    /// <summary>Таймаут обычного запроса клиента.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(8);
    /// <summary>Таймаут поиска.</summary>
    public static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(20);
}
