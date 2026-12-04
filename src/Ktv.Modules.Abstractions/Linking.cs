namespace Ktv.Modules.Abstractions;

/// <summary>Устройство, с которого начат вход (всё необязательно, каждое ≤ 64 символов).</summary>
/// <param name="Model">Модель.</param>
/// <param name="Platform">Платформа.</param>
/// <param name="Os">ОС.</param>
public sealed record DeviceInfo(string? Model, string? Platform, string? Os)
{
    /// <summary>Неизвестное устройство.</summary>
    public static DeviceInfo Unknown { get; } = new(null, null, null);
}

/// <summary>Начало привязки аккаунта сервиса.</summary>
/// <param name="UserCode">Код, который пользователь вводит на сайте сервиса.</param>
/// <param name="VerificationUrl">Куда идти вводить код.</param>
/// <param name="Interval">Интервал опроса.</param>
/// <param name="ExpiresIn">Время жизни кода.</param>
/// <param name="State">Непрозрачное состояние модуля для <see cref="IKtvModule.PollLinkAsync"/>. Ядро его шифрует.</param>
public sealed record LinkStart(string UserCode, string VerificationUrl, TimeSpan Interval, TimeSpan ExpiresIn, string State);

/// <summary>Статус привязки.</summary>
public enum LinkStatus
{
    /// <summary>Ждём пользователя.</summary>
    Pending,
    /// <summary>Готово.</summary>
    Authorized,
    /// <summary>Отказ.</summary>
    Denied,
    /// <summary>Код истёк.</summary>
    Expired,
}

/// <summary>Результат опроса привязки.</summary>
/// <param name="Status">Статус.</param>
/// <param name="Credential">Учётные данные модуля при <see cref="LinkStatus.Authorized"/>. Ядро их шифрует в токен Reelo.</param>
public sealed record LinkPoll(LinkStatus Status, string? Credential = null)
{
    /// <summary>Ждём.</summary>
    public static LinkPoll Pending { get; } = new(LinkStatus.Pending);
}
