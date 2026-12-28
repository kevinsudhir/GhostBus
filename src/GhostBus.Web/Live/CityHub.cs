using System.Threading.RateLimiting;
using Microsoft.AspNetCore.SignalR;

namespace GhostBus.Web.Live;

/// <summary>
/// Sends changes to every open map. A browser connects, asks for the whole picture once, and then applies the updates.
/// </summary>
public sealed class CityHub(LiveState live) : Hub
{
    public const string Address = "/hubs/city";
    public const string UpdateEvent = "update";

    /// <summary>A map asks once, and again after missing something. This leaves plenty of room for both.</summary>
    private static readonly FixedWindowRateLimiterOptions SnapshotLimit = new() { PermitLimit = 10, Window = TimeSpan.FromSeconds(10) };

    private RateLimiter? Limiter
    {
        get => Context.Items[nameof(Limiter)] as RateLimiter;
        set => Context.Items[nameof(Limiter)] = value;
    }

    public override Task OnConnectedAsync()
    {
        Limiter = new FixedWindowRateLimiter(SnapshotLimit);
        return Task.CompletedTask;
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        Limiter?.Dispose();
        return Task.CompletedTask;
    }

    public LiveSnapshotDto GetSnapshot()
    {
        using var permit = Limiter?.AttemptAcquire();
        if (permit is { IsAcquired: false })
        {
            Context.Abort(); // Refusing alone would leave it free to go on asking, and each refusal fills the log.
            throw new HubException("Too many requests.");
        }

        return live.Snapshot();
    }
}
