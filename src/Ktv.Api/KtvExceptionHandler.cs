using Ktv.Core.Catalog;
using Ktv.Core.Security;
using Ktv.Modules.Abstractions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Ktv.Api;

/// <summary>
/// Ошибки → ProblemDetails. Сбои upstream — 502/504: Reelo не «запоминает» их на 10 минут, в отличие от прочих 4xx/5xx.
/// </summary>
internal sealed partial class KtvExceptionHandler(IProblemDetailsService problems, ILogger<KtvExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title) = exception switch
        {
            KtvNotFoundException => (StatusCodes.Status404NotFound, "Не найдено"),
            KtvBadRequestException => (StatusCodes.Status400BadRequest, "Неверный запрос"),
            KtvUnauthorizedException or ModuleUnauthorizedException => (StatusCodes.Status401Unauthorized, "Нужно войти заново"),
            TimeoutException => (StatusCodes.Status504GatewayTimeout, "Сервис не ответил вовремя"),
            OperationCanceledException when http.RequestAborted.IsCancellationRequested => (499, "Клиент отменил запрос"),
            ModuleUpstreamException => (StatusCodes.Status502BadGateway, "Сервис недоступен"),
            _ => (StatusCodes.Status500InternalServerError, "Внутренняя ошибка"),
        };

        if (status >= 500) LogFailure(logger, exception, http.Request.Method, SecretMasker.MaskUrl(http.Request.Path + http.Request.QueryString), status);
        http.Response.StatusCode = status;
        http.Response.Headers.CacheControl = "no-store";
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = title,
                // Сообщения модулей не содержат секретов, но на всякий случай маскируем.
                Detail = status == 500 ? null : SecretMasker.MaskText(exception.Message),
            },
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Method} {Url} -> {Status}")]
    private static partial void LogFailure(ILogger logger, Exception exception, string method, string url, int status);
}
