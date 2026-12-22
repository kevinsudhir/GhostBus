using GhostBus.Web;
using GhostBus.Web.Data;
using GhostBus.Web.Live;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContextFactory<GhostBusDb>(options => options.UseGhostBusDatabase(
    builder.Configuration.GetConnectionString("GhostBus")
    ?? throw new InvalidOperationException("Set ConnectionStrings:GhostBus to the database's address.")));
builder.Services.AddSettings();
builder.Services.AddTracking(builder.Configuration["BODS_API_KEY"]);
builder.Services.AddApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseResponseCompression();
app.UseRateLimiter();

app.MapHealthChecks("/health");
app.MapOpenApi();
app.MapHub<CityHub>(CityHub.Address);
app.MapGroup("/api").MapLiveEndpoints();

await using (var db = await app.Services.GetRequiredService<IDbContextFactory<GhostBusDb>>().CreateDbContextAsync())
{
    await db.Database.MigrateAsync();
}

await app.RunAsync();
