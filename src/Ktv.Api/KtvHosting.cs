using System.Threading.RateLimiting;
using Ktv.Core.Catalog;
using Ktv.Core.Security;
using Ktv.Modules.Demo;
using Ktv.Modules.Filmix;
using Ktv.Modules.Kinopub;
using Microsoft.AspNetCore.HttpOverrides;

namespace Ktv.Api;

/// <summary>Регистрация сервисов KTV из конфигурации <c>KTV_*</c>.</summary>
public static class KtvHosting
{
    /// <summary>Сервисы плагина.</summary>
    public static IServiceCollection AddKtv(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<KtvOptions>(o =>
        {
            o.PublicUrl = config["PUBLIC_URL"] is { Length: > 0 } url ? url : null;
            if (int.TryParse(config["TTL"], out var ttl)) o.Ttl = ttl;
            if (config["NAME"] is { Length: > 0 } name) o.Name = name;
            if (config["VERSION"] is { Length: > 0 } version) o.Version = version;
            if (bool.TryParse(config["PRIMARY"], out var primary)) o.Primary = primary;
            if (bool.TryParse(config["ENABLE_SEARCH"], out var search)) o.EnableSearch = search;
            if (bool.TryParse(config["ENABLE_AUTH"], out var auth)) o.EnableAuth = auth;
        });

        var keyRing = KeyRing.Parse(config["KEYS"], config["ACTIVE_KEY"]);
        services.AddSingleton(keyRing);
        services.AddSingleton<Sealer>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ReeloTokens>();
        services.AddSingleton<ModuleRegistry>();
        services.AddSingleton<ManifestBuilder>();
        services.AddSingleton<KtvCatalog>();

        var modules = (config["MODULES"] ?? "fmx").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var module in modules)
        {
            switch (module)
            {
                case FilmixModule.ModuleKey:
                    services.AddFilmixModule(o =>
                    {
                        if (config["FILMIX_HOSTS"] is { Length: > 0 } hosts) o.Hosts = [.. hosts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
                        if (config["FILMIX_SITE"] is { Length: > 0 } site) o.Site = site;
                        if (config["FILMIX_APK"] is { Length: > 0 } apk) o.ApkVersion = apk;
                        if (config["FILMIX_GUEST_DEV_ID"] is { Length: > 0 } dev) o.GuestDeviceId = dev;
                        if (int.TryParse(config["FILMIX_QUALITIES_PER_VOICE"], out var q)) o.QualitiesPerVoice = q;
                    });
                    break;
                case KinopubModule.ModuleKey:
                    services.AddKinopubModule(o =>
                    {
                        o.ClientId = config["KINOPUB_CLIENT_ID"];
                        o.ClientSecret = config["KINOPUB_CLIENT_SECRET"];
                        if (config["KINOPUB_API"] is { Length: > 0 } api) o.ApiBase = api;
                        if (config["KINOPUB_SESSIONS"] is { Length: > 0 } path) o.SessionsPath = path;
                        if (int.TryParse(config["KINOPUB_PER_PAGE"], out var perPage) && perPage is >= 1 and <= 50) o.PerPage = perPage;
                    });
                    break;
                case DemoModule.ModuleKey:
                    services.AddDemoModule();
                    break;
                default:
                    throw new InvalidOperationException($"KTV_MODULES: неизвестный модуль '{module}'. Доступны: fmx, kpub, demo.");
            }
        }

        services.AddProblemDetails();
        services.AddExceptionHandler<KtvExceptionHandler>();
        services.ConfigureHttpJsonOptions(o => Ktv.Core.Reelo.ReeloJson.Configure(o.SerializerOptions));
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            o.KnownIPNetworks.Clear(); // за Caddy в той же docker-сети
            o.KnownProxies.Clear();
        });
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
                RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "?", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = int.TryParse(config["RATE_LIMIT_PER_MINUTE"], out var limit) ? limit : 300,
                    Window = TimeSpan.FromMinutes(1),
                }));
        });
        return services;
    }
}
