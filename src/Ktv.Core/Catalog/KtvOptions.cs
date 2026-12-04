namespace Ktv.Core.Catalog;

/// <summary>Настройки плагина (переменные окружения <c>KTV_*</c>).</summary>
public sealed class KtvOptions
{
    /// <summary><c>id</c> манифеста.</summary>
    public string Id { get; set; } = "ktv";
    /// <summary>Название в Reelo.</summary>
    public string Name { get; set; } = "KTV";
    /// <summary>Описание (≤ 240).</summary>
    public string Description { get; set; } = "Ваши онлайн-кинотеатры в Reelo: каталог, поиск и просмотр через один плагин.";
    /// <summary>Версия (≤ 40).</summary>
    public string Version { get; set; } = "0.1.0";
    /// <summary>Автор (≤ 60).</summary>
    public string Author { get; set; } = "ktv";
    /// <summary>Домашняя страница (https).</summary>
    public string? Homepage { get; set; } = "https://github.com/kirilltrofim/ktv";
    /// <summary>
    /// Внешний адрес плагина (<c>KTV_PUBLIC_URL</c>, например <c>https://ktv.example.org</c>).
    /// Задан — адреса в манифесте абсолютные; не задан — относительные от манифеста.
    /// </summary>
    public string? PublicUrl { get; set; }
    /// <summary>Кэш рядов в Reelo, секунды (300..86400).</summary>
    public int Ttl { get; set; } = 3600;
    /// <summary>
    /// Предлагать плагин как основной источник профиля (<c>KTV_PRIMARY</c>, по умолчанию <c>true</c>).
    /// <c>false</c> — дополнение: свой пункт бокового меню и ряды на главной сразу после установки.
    /// </summary>
    public bool Primary { get; set; } = true;
    /// <summary>Объявлять поиск.</summary>
    public bool EnableSearch { get; set; } = true;
    /// <summary>Объявлять вход (если есть модуль с входом).</summary>
    public bool EnableAuth { get; set; } = true;
    /// <summary>Общий таймаут поиска по модулям (меньше 20 с клиента).</summary>
    public TimeSpan SearchTimeout { get; set; } = TimeSpan.FromSeconds(17);
}
