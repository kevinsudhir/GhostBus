using GhostBus.Web.Data;
using GhostBus.Web.Live;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GhostBus.Web.Tests.Live;

/// <summary>The real application with its background work left out, so a test decides what happens.</summary>
internal sealed class TestApp(DbContextOptions<GhostBusDb> database, params (string Key, string Value)[] settings)
    : WebApplicationFactory<LiveState> // Any type from the application identifies it.
{
    /// <param name="visitorAddress">Where the visitor is, as a proxy would report it.</param>
    public HubConnection ConnectToHub(string? visitorAddress = null) => new HubConnectionBuilder()
        .WithUrl(new Uri(Server.BaseAddress, "hubs/city"), options =>
        {
            options.HttpMessageHandlerFactory = _ => Server.CreateHandler();
            if (visitorAddress is not null)
            {
                options.Headers.Add("X-Real-IP", visitorAddress);
            }
        })
        .Build();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:GhostBus", RelationalOptionsExtension.Extract(database).ConnectionString);
        builder.UseSetting("BODS_API_KEY", "");
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            foreach (var work in services.Where(service => service.ServiceType == typeof(IHostedService)
                && service.ImplementationType?.Assembly == typeof(GhostBusDb).Assembly).ToList())
            {
                services.Remove(work);
            }
        });
    }
}
