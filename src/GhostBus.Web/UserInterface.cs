using Microsoft.AspNetCore.StaticFiles;

namespace GhostBus.Web;

/// <summary>Serves the built UI, so the whole application runs at one address.</summary>
internal static class UserInterface
{
    /// <summary>
    /// Only this application's own code may run. The map tiles are the one thing that comes from elsewhere,
    /// and the map library starts its workers from "blob:" addresses.
    /// </summary>
    private const string ContentPolicy =
        "default-src 'self'; connect-src 'self' https://tiles.openfreemap.org; img-src 'self' data: blob:; " +
        "worker-src 'self' blob:; style-src 'self' 'unsafe-inline'; object-src 'none'; base-uri 'self'; frame-ancestors 'none'";

    private static readonly StaticFileOptions Files = new() { OnPrepareResponse = SetCaching };

    public static void UseUserInterface(this WebApplication app)
    {
        app.Use((context, next) =>
        {
            context.Response.Headers.ContentSecurityPolicy = ContentPolicy;
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return next();
        });
        app.UseStaticFiles(Files);
    }

    /// <summary>The browser decides which page to show, so every address that is not a file or data opens the UI.</summary>
    public static void MapUserInterface(this WebApplication app) => app.MapFallbackToFile("index.html", Files);

    private static void SetCaching(StaticFileResponseContext context) =>
        context.Context.Response.Headers.CacheControl = context.Context.Request.Path.StartsWithSegments("/assets")
            ? "public, max-age=31536000, immutable" // These names change whenever their contents do.
            : "no-cache";
}
