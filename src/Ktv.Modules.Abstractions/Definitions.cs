namespace Ktv.Modules.Abstractions;

/// <summary>Куда на главной Reelo может встать ряд.</summary>
public enum HomeSlot
{
    /// <summary>Не привязан.</summary>
    None,
    /// <summary>Фильмы.</summary>
    Movies,
    /// <summary>Сериалы.</summary>
    Series,
    /// <summary>Популярное.</summary>
    Popular,
    /// <summary>Лучшее.</summary>
    TopRated,
}

/// <summary>Иконка раздела.</summary>
public enum SectionIcon
{
    /// <summary>Без иконки.</summary>
    None,
    /// <summary>Фильмы.</summary>
    Movies,
    /// <summary>Сериалы.</summary>
    Series,
    /// <summary>Мультфильмы.</summary>
    Cartoons,
    /// <summary>Видео.</summary>
    Video,
}

/// <summary>Ряд главной.</summary>
/// <param name="Id">Локальный id: <c>[a-z0-9-]</c>.</param>
/// <param name="Title">Заголовок.</param>
/// <param name="Home">Слот главной.</param>
public sealed record RowDefinition(string Id, string Title, HomeSlot Home = HomeSlot.None);

/// <summary>Раздел каталога.</summary>
/// <param name="Id">Локальный id: <c>[a-z0-9-]</c>.</param>
/// <param name="Title">Заголовок.</param>
/// <param name="Kind">Тип содержимого.</param>
/// <param name="Icon">Иконка.</param>
public sealed record SectionDefinition(string Id, string Title, ContentKind Kind, SectionIcon Icon = SectionIcon.None)
{
    /// <summary>Фильтры раздела. Объявлять только то, что upstream реально умеет.</summary>
    public IReadOnlyList<FilterDefinition> Filters { get; init; } = [];
}

/// <summary>Определение фильтра. Ключи ограничены контрактом Reelo.</summary>
/// <param name="Key">Ключ фильтра.</param>
/// <param name="Title">Заголовок.</param>
/// <param name="Options">Варианты.</param>
public sealed record FilterDefinition(FilterKey Key, string Title, IReadOnlyList<FilterOption> Options);

/// <summary>Вариант фильтра.</summary>
/// <param name="Id">Значение, уходящее в query.</param>
/// <param name="Title">Подпись.</param>
public sealed record FilterOption(string Id, string Title);

/// <summary>Допустимые ключи фильтров Reelo.</summary>
public enum FilterKey
{
    /// <summary>Жанр.</summary>
    Genre,
    /// <summary>Страна.</summary>
    Country,
    /// <summary>Год.</summary>
    Year,
    /// <summary>Минимальный рейтинг.</summary>
    MinRating,
    /// <summary>Минимальный рейтинг КиноПоиска.</summary>
    MinKinopoiskRating,
    /// <summary>Минимальный рейтинг IMDb.</summary>
    MinImdbRating,
    /// <summary>Сортировка.</summary>
    Sort,
}
