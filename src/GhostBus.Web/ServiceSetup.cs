using System.Threading.RateLimiting;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;
using GhostBus.Web.Live;
using GhostBus.Web.Running;
using GhostBus.Web.Timetables;
using Microsoft.Extensions.Options;

namespace GhostBus.Web;

internal static class ServiceSetup
{
    private const int RequestsPerWindow = 100;
    private static readonly TimeSpan RequestWindow = TimeSpan.FromSeconds(10);

    public static void AddSettings(this IServiceCollection services)
    {
        services.AddSingleton<IValidateOptions<TrackingOptions>, TrackingOptionsValidator>();
        AddSection<TrackingOptions>("Tracking");
        AddSection<CityOptions>("City");
        AddSection<DemoOptions>("Demo");

        void AddSection<T>(string section)
            where T : class
        {
            services.AddOptions<T>().BindConfiguration(section).ValidateDataAnnotations().ValidateOnStart();
            services.AddSingleton(provider => provider.GetRequiredService<IOptions<T>>().Value);
        }
    }

    public static void AddTracking(this IServiceCollection services, string? bodsApiKey)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<TimetableStore>();
        services.AddSingleton<LiveState>();
        services.AddSingleton<IUpdateSink>(provider => provider.GetRequiredService<LiveState>());
        services.AddSingleton<RunProcessor>();
        services.AddHostedService<TrackingService>();
        services.AddHostedService<RetentionService>();
        if (string.IsNullOrWhiteSpace(bodsApiKey))
        {
            return;
        }

        services.AddHttpClient(nameof(BodsClient), http =>
            {
                http.BaseAddress = BodsClient.BaseAddress;
                http.Timeout = TimeSpan.FromSeconds(15);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
        services.AddSingleton(provider =>
            new BodsClient(provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(BodsClient)), bodsApiKey.Trim()));
        services.AddHostedService<TimetableUpdateService>();
    }

    public static void AddApi(this IServiceCollection services)
    {
        services.AddSignalR();
        services.AddOpenApi();
        services.AddProblemDetails();
        services.AddResponseCompression(options => options.EnableForHttps = true);
        services.AddHealthChecks().AddDbContextCheck<GhostBusDb>();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
                    ? RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = RequestsPerWindow, Window = RequestWindow })
                    : RateLimitPartition.GetNoLimiter(""));
        });
    }
}
