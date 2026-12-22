using GhostBus.Web.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<GhostBusDb>(options =>
    options.UseGhostBusDatabase(builder.Configuration.GetConnectionString("GhostBus") ?? ""));

var app = builder.Build();

await app.RunAsync();
