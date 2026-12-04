namespace Ktv.Modules.Kinopub;

/// <summary>Настройки модуля Kinopub (<c>KTV_KINOPUB_*</c>).</summary>
public sealed class KinopubOptions
{
    /// <summary>База API.</summary>
    public string ApiBase { get; set; } = "https://api.service-kp.com/";
    /// <summary><c>client_id</c> приложения (выдаёт support@kino.pub). Только из env.</summary>
    public string? ClientId { get; set; }
    /// <summary><c>client_secret</c> приложения. Только из env, в логи не попадает.</summary>
    public string? ClientSecret { get; set; }
    /// <summary>Где вводить код, если API не вернул <c>verification_uri</c>.</summary>
    public string VerificationUrl { get; set; } = "https://kino.pub/device";
    /// <summary>Файл SQLite с сессиями (access/refresh зашифрованы).</summary>
    public string SessionsPath { get; set; } = "data/ktv-sessions.db";
    /// <summary>Элементов на страницу списков.</summary>
    public int PerPage { get; set; } = 25;
    /// <summary>Таймаут одного запроса к API (у Reelo 8 с на весь ответ).</summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(6);
    /// <summary>Как назвать устройство в списке устройств Kinopub.</summary>
    public string DeviceTitle { get; set; } = "KTV";
}
