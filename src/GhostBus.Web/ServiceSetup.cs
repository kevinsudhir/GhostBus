using System.Threading.RateLimiting;
using GhostBus.Core.Tracking;
using GhostBus.Web.Collection;
using GhostBus.Web.Data;
using GhostBus.Web.Live;
using GhostBus.Web.Running;
using GhostBus.Web.Timetables;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace GhostBus.Web;

internal static class ServiceSetup
{
    private const int RequestsPerWindow = 100;

    /// <summary>A first visit loads the line of every route in the city. Browsers then keep them for a day.</summary>
    private const int LineRequestsPerWindow = 1000;

    /// <summary>Every open map is sent all the changes, so one visitor must not be able to open thousands.</summary>
    private const int MapsPerVisitor = 20;

    /// <summary>Room for the lines of every route in a city, in a container with little memory.</summary>
    private const long RememberedBytes = 32 * 1024 * 1024;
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

        services.AddHttpClient(nameof(BodsClient), http => http.BaseAddress = BodsClient.BaseAddress)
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
        services.AddOutputCache(options => options.SizeLimit = RememberedBytes);
        services.AddHealthChecks().AddDbContextCheck<GhostBusDb>();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                KeepsMapOpen(context.Request)
                    ? RateLimitPartition.GetConcurrencyLimiter(
                        $"maps {context.Connection.RemoteIpAddress}",
                        _ => new ConcurrencyLimiterOptions { PermitLimit = MapsPerVisitor })
                : LimitFor(context.Request.Path) is { } limit
                    ? RateLimitPartition.GetFixedWindowLimiter(
                        $"{limit} {context.Connection.RemoteIpAddress}",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = RequestWindow })
                    : RateLimitPartition.GetNoLimiter(""));
        });
    }

    /// <summary>Takes each visitor's address from the host's proxy, so that the limits count visitors and not the proxy.</summary>
    public static void AddVisitorAddresses(this IServiceCollection services, string? header) =>
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            if (header is null)
            {
                return;
            }

            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
            options.ForwardedForHeaderName = header;

            // The proxy's own address is not known in advance. Nothing else can reach the application there.
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

    /// <summary>The request that carries a map's updates lasts as long as the map is open. Other requests to the hub are short.</summary>
    private static bool KeepsMapOpen(HttpRequest request) =>
        request.Path.StartsWithSegments(CityHub.Address) && (HttpMethods.IsGet(request.Method) || HttpMethods.IsConnect(request.Method));

    private static int? LimitFor(PathString path) =>
        path.StartsWithSegments("/api/lines", StringComparison.OrdinalIgnoreCase) ? LineRequestsPerWindow
        : path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) || path.StartsWithSegments(CityHub.Address) ? RequestsPerWindow
        : null;
}
