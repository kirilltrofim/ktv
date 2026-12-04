using Ktv.Core.Security;
using Ktv.Modules.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Ktv.Modules.Filmix;

/// <summary>Регистрация модуля Filmix.</summary>
public static class FilmixServiceCollectionExtensions
{
    /// <summary>Подключить модуль Filmix (<c>fmx</c>).</summary>
    public static IServiceCollection AddFilmixModule(this IServiceCollection services, Action<FilmixOptions>? configure = null)
    {
        services.AddOptions<FilmixOptions>().Configure(o => configure?.Invoke(o));
        services.AddMemoryCache();
        services.TryAddTransient<MaskingLoggingHandler>();
        services.AddHttpClient<FilmixApi>(c =>
            {
                c.Timeout = Timeout.InfiniteTimeSpan; // таймаут — на каждый запрос в FilmixApi
                c.DefaultRequestHeaders.UserAgent.ParseAdd("okhttp/4.12.0"); // TODO: verify live — какой UA ждёт API
            })
            .RemoveAllLoggers() // стандартный лог пишет URL с user_dev_token
            .AddHttpMessageHandler<MaskingLoggingHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            });
        services.AddSingleton<FilmixModule>(sp => new FilmixModule(
            sp.GetRequiredService<FilmixApi>(),
            sp.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>(),
            sp.GetRequiredService<IOptions<FilmixOptions>>()));
        services.AddSingleton<IKtvModule>(sp => sp.GetRequiredService<FilmixModule>());
        return services;
    }
}
