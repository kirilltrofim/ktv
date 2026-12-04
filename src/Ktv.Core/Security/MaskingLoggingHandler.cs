using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Ktv.Core.Security;

/// <summary>
/// Логирование исходящих запросов модулей с маскированием секретов. Стандартное логирование HttpClient
/// отключается (<c>RemoveAllLoggers</c>), вместо него — этот обработчик.
/// </summary>
public sealed partial class MaskingLoggingHandler(ILogger<MaskingLoggingHandler> logger) : DelegatingHandler
{
    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var url = SecretMasker.MaskUrl(request.RequestUri);
        try
        {
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            LogResponse(logger, request.Method.Method, url, (int)response.StatusCode, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return response;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            LogFailure(logger, request.Method.Method, url, ex.GetType().Name, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "upstream {Method} {Url} -> {Status} in {ElapsedMs:0}ms")]
    private static partial void LogResponse(ILogger logger, string method, string url, int status, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "upstream {Method} {Url} failed: {Error} after {ElapsedMs:0}ms")]
    private static partial void LogFailure(ILogger logger, string method, string url, string error, double elapsedMs);
}
