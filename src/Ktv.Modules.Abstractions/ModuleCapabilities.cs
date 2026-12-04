namespace Ktv.Modules.Abstractions;

/// <summary>Возможности модуля.</summary>
/// <param name="Search">Поддерживает поиск.</param>
/// <param name="Link">Поддерживает вход по коду устройства.</param>
/// <param name="FreshStreams">Ссылки на потоки короткоживущие: клиент должен перезапрашивать карточку перед просмотром.</param>
public sealed record ModuleCapabilities(bool Search, bool Link, bool FreshStreams);
