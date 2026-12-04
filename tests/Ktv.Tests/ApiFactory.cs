using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WireMock.Server;

namespace Ktv.Tests;

/// <summary>Ktv.Api в памяти; Filmix — WireMock. Логи собираются, чтобы проверить отсутствие секретов.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public WireMockServer Filmix { get; } = WireMockServer.Start();
    public CapturingLoggerProvider Logs { get; } = new();
    public string Modules { get; init; } = "fmx";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("MODULES", Modules);
        builder.UseSetting("FILMIX_HOSTS", Filmix.Url + "/api/v2/");
        builder.UseSetting("FILMIX_SITE", "https://filmix.example");
        builder.UseSetting("KEYS", "k1:" + Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()));
        builder.ConfigureLogging(l => l.AddProvider(Logs).SetMinimumLevel(LogLevel.Trace));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Filmix.Stop();
        base.Dispose(disposing);
    }
}

public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _messages = new();

    public IReadOnlyCollection<string> Messages => _messages;

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void Dispose() { }

    private sealed class Logger(CapturingLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            owner._messages.Enqueue($"{category}: {formatter(state, exception)} {exception}");
    }
}
