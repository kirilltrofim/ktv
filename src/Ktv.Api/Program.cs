using Ktv.Api;
using Ktv.Core.Security;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEnvironmentVariables("KTV_");
builder.Services.AddKtv(builder.Configuration);

var app = builder.Build();

if (app.Services.GetRequiredService<KeyRing>().IsEphemeral)
    app.Logger.LogWarning("KTV_KEYS не задан: ключ шифрования временный, токены Reelo умрут при перезапуске. Сгенерируйте: {Example}", "k1:<base64 32 байта>");

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseReeloHttp();
app.UseRateLimiter();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public, max-age=86400",
});
app.MapReelo();
app.Run();

/// <summary>Точка входа (нужна WebApplicationFactory в тестах).</summary>
public partial class Program;

namespace Ktv.Api
{
    /// <summary>Маркер сборки Ktv.Api для WebApplicationFactory из других exe (зонды, экспорт статики).</summary>
    public sealed class ApiAssemblyMarker;
}
