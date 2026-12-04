using Ktv.Core.Catalog;
using Ktv.Core.Reelo;
using Ktv.Modules.Abstractions;

namespace Ktv.Api;

/// <summary>Эндпоинты контракта Reelo. Тонкие: вся логика в <see cref="KtvCatalog"/>.</summary>
internal static class ReeloEndpoints
{
    public static IEndpointRouteBuilder MapReelo(this IEndpointRouteBuilder app)
    {
        app.MapGet("/" + Routes.Manifest, (HttpContext http, ManifestBuilder builder) =>
        {
            http.CachePublic(TimeSpan.FromMinutes(5));
            return Results.Json(builder.BuildV2(), ReeloJson.Options);
        });

        app.MapGet("/" + Routes.ManifestV1, (HttpContext http, ManifestBuilder builder) =>
        {
            http.CachePublic(TimeSpan.FromMinutes(5));
            return Results.Json(builder.BuildV1(), ReeloJson.Options);
        });

        app.MapGet("/rows/{rowId}.json", async (string rowId, HttpContext http, KtvCatalog catalog, CancellationToken ct) =>
        {
            var result = await catalog.GetRowAsync(rowId, http.Context(), ct);
            http.CachePublic(TimeSpan.FromMinutes(5));
            return Results.Json(result, ReeloJson.Options);
        });

        app.MapGet("/catalog/{sectionId}/filters.json", (string sectionId, HttpContext http, KtvCatalog catalog) =>
            Results.Json(catalog.GetFilters(sectionId), ReeloJson.Options));

        app.MapGet("/catalog/{sectionId}/{page:int}.json", async (string sectionId, int page, HttpContext http, KtvCatalog catalog, CancellationToken ct) =>
        {
            var query = http.Request.Query.ToDictionary(q => q.Key, q => q.Value.ToString());
            var result = await catalog.GetSectionAsync(sectionId, page, query, http.Context(), ct);
            http.CachePublic(TimeSpan.FromMinutes(5));
            return Results.Json(result, ReeloJson.Options);
        });

        app.MapGet("/search.json", async (string? q, int? page, HttpContext http, KtvCatalog catalog, CancellationToken ct) =>
            Results.Json(await catalog.SearchAsync(q, page ?? 1, http.Context(), ct), ReeloJson.Options));

        // Потоки короткоживущие (freshStreams) → карточку не кэшируем.
        app.MapGet("/item/{id}.json", async (string id, HttpContext http, KtvCatalog catalog, CancellationToken ct) =>
            Results.Json(await catalog.GetItemAsync(id, http.Context(), ct), ReeloJson.Options));

        app.MapPost("/" + Routes.AuthStart, async (AuthStartRequest? body, KtvCatalog catalog, CancellationToken ct) =>
        {
            var d = body?.Device;
            var device = new DeviceInfo(Cut(d?.Model), Cut(d?.Platform), Cut(d?.Os));
            return Results.Json(await catalog.StartLinkAsync(device, ct), ReeloJson.Options);
        });

        app.MapPost("/" + Routes.AuthPoll, async (AuthPollRequest? body, KtvCatalog catalog, CancellationToken ct) =>
            Results.Json(await catalog.PollLinkAsync(body?.Session, ct), ReeloJson.Options));

        app.MapGet("/health", () => Results.Text("ok"));
        return app;
    }

    private static string? Cut(string? s) => s is null ? null : s.Length <= 64 ? s : s[..64];
}
