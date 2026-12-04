namespace Ktv.Modules.Filmix;

/// <summary>Настройки модуля Filmix (<c>KTV_FILMIX_*</c>).</summary>
public sealed class FilmixOptions
{
    /// <summary>
    /// Кандидаты базового адреса API в порядке перебора (<c>KTV_FILMIX_HOSTS</c>, через запятую).
    /// Рабочий выбирается пробой <c>check_update</c>. // TODO: verify live — https у filmixapp.cyou.
    /// </summary>
    public List<string> Hosts { get; set; } = ["https://filmixapp.cyou/api/v2/", "http://filmixapp.cyou/api/v2/"];

    /// <summary>Сайт (зеркало), где пользователь вводит код: <c>{Site}/consoles</c> (<c>KTV_FILMIX_SITE</c>). // TODO: verify live — актуальное зеркало.</summary>
    public string Site { get; set; } = "https://filmix.my";

    /// <summary>Версия APK в отпечатке устройства. Разные клиенты шлют 2.0.1 / 2.0.9 / 2.2.10.0. // TODO: verify live.</summary>
    public string ApkVersion { get; set; } = "2.2.10.0";

    /// <summary>Модель устройства в отпечатке.</summary>
    public string DeviceName { get; set; } = "KTV";

    /// <summary>Производитель в отпечатке.</summary>
    public string DeviceVendor { get; set; } = "KTV";

    /// <summary>Версия Android в отпечатке.</summary>
    public string DeviceOs { get; set; } = "11";

    /// <summary>id устройства для гостевых запросов (16 hex). Пусто — случайный при старте (<c>KTV_FILMIX_GUEST_DEV_ID</c>).</summary>
    public string? GuestDeviceId { get; set; }

    /// <summary>Таймаут одного запроса к Filmix: укладываемся в 8 с клиента Reelo.</summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(6);

    /// <summary>Сколько качеств отдавать на одну озвучку (1–2), пока влезаем в 16 потоков.</summary>
    public int QualitiesPerVoice { get; set; } = 2;

    /// <summary>Время жизни кода входа. API его не сообщает, go-filmix считает 15 минут.</summary>
    public TimeSpan LinkLifetime { get; set; } = TimeSpan.FromMinutes(15);
}
