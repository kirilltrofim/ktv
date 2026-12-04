namespace Ktv.Modules.Abstractions;

/// <summary>Сервис модуля недоступен или ответил ошибкой (→ HTTP 502).</summary>
public class ModuleUpstreamException : Exception
{
    /// <summary>Создать.</summary>
    public ModuleUpstreamException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>Учётные данные модуля недействительны (→ HTTP 401, «войти заново»).</summary>
public sealed class ModuleUnauthorizedException : Exception
{
    /// <summary>Создать.</summary>
    public ModuleUnauthorizedException(string message) : base(message) { }
}
