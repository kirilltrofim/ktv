namespace Ktv.Modules.Abstractions;

/// <summary>
/// Модуль KTV: источник контента (онлайн-кинотеатр, медиасервер и т.п.).
/// Модуль ничего не знает о Reelo: он отдаёт нейтральные модели, маппинг в контракт Reelo живёт в Ktv.Core.
/// </summary>
public interface IKtvModule
{
    /// <summary>Короткий ключ модуля: префикс ID элементов (<c>fmx</c>, <c>kpub</c>, <c>jf</c>). <c>[a-z0-9]{1,8}</c>.</summary>
    string Key { get; }

    /// <summary>Название модуля для людей (<c>Filmix</c>).</summary>
    string DisplayName { get; }

    /// <summary>Что модуль умеет.</summary>
    ModuleCapabilities Capabilities { get; }

    /// <summary>Ряды главной, которые модуль предлагает. Порядок важен.</summary>
    IReadOnlyList<RowDefinition> GetRows();

    /// <summary>Разделы каталога, которые модуль предлагает. Порядок важен.</summary>
    IReadOnlyList<SectionDefinition> GetSections();

    /// <summary>Элементы ряда главной.</summary>
    Task<ContentPage> GetRowItemsAsync(string rowId, ModuleContext context, CancellationToken cancellationToken);

    /// <summary>Страница раздела каталога. Фильтры применяются до пагинации.</summary>
    /// <param name="sectionId">Локальный id раздела из <see cref="GetSections"/>.</param>
    /// <param name="filters">Выбранные значения фильтров: ключ фильтра → id опции. Неизвестные ключи уже отброшены.</param>
    /// <param name="page">Номер страницы, 1..100.</param>
    /// <param name="context">Учётные данные и настройки запроса.</param>
    /// <param name="cancellationToken">Отмена.</param>
    Task<ContentPage> GetCatalogAsync(string sectionId, IReadOnlyDictionary<string, string> filters, int page, ModuleContext context, CancellationToken cancellationToken);

    /// <summary>Поиск. Вызывается, только если <see cref="ModuleCapabilities.Search"/>.</summary>
    Task<ContentPage> SearchAsync(string query, int page, ModuleContext context, CancellationToken cancellationToken);

    /// <summary>Карточка с потоками (фильм) или сезонами (сериал). <c>null</c> — не найдено.</summary>
    Task<ContentDetails?> GetItemAsync(string localId, ModuleContext context, CancellationToken cancellationToken);

    /// <summary>Начать привязку аккаунта по коду устройства сервиса. Вызывается, только если <see cref="ModuleCapabilities.Link"/>.</summary>
    Task<LinkStart> BeginLinkAsync(DeviceInfo device, CancellationToken cancellationToken);

    /// <summary>Проверить привязку. <paramref name="linkState"/> — непрозрачное состояние из <see cref="LinkStart.State"/>.</summary>
    Task<LinkPoll> PollLinkAsync(string linkState, CancellationToken cancellationToken);
}
