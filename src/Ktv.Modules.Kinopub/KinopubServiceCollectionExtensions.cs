using Ktv.Core.Security;
using Ktv.Core.Sessions;
using Ktv.Modules.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Ktv.Modules.Kinopub;

/// <summary>Регистрация модуля Kinopub.</summary>
public static class KinopubServiceCollectionExtensions
{
    /// <summary>Подключить модуль Kinopub (<c>kpub</c>). Сессии — в SQLite (<see cref="KinopubOptions.SessionsPath"/>), если хранилище не задано раньше.</summary>
    public static IServiceCollection AddKinopubModule(this IServiceCollection services, Action<KinopubOptions>? configure = null)
    {
        services.AddOptions<KinopubOptions>().Configure(o => configure?.Invoke(o));
        services.TryAddTransient<MaskingLoggingHandler>();
        services.TryAddSingleton<ISessionStore>(sp => new SqliteSessionStore(
            sp.GetRequiredService<IOptions<KinopubOptions>>().Value.SessionsPath,
            sp.GetRequiredService<Sealer>(),
            sp.GetRequiredService<TimeProvider>()));
        services.AddHttpClient<KinopubApi>(c =>
            {
                c.Timeout = Timeout.InfiniteTimeSpan; // таймаут — на каждый запрос в KinopubApi
                c.DefaultRequestHeaders.UserAgent.ParseAdd("KTV/0.1");
            })
            .RemoveAllLoggers() // стандартный лог пишет URL с access_token и client_secret
            .AddHttpMessageHandler<MaskingLoggingHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            });
        services.AddSingleton<KinopubSessions>(sp => new KinopubSessions(
            sp.GetRequiredService<ISessionStore>(), sp.GetRequiredService<KinopubApi>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<KinopubModule>(sp => new KinopubModule(
            sp.GetRequiredService<KinopubApi>(), sp.GetRequiredService<KinopubSessions>(), sp.GetRequiredService<IOptions<KinopubOptions>>()));
        services.AddSingleton<IKtvModule>(sp => sp.GetRequiredService<KinopubModule>());
        return services;
    }
}
