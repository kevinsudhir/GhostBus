using Microsoft.AspNetCore.SignalR;

namespace GhostBus.Web.Live;

/// <summary>
/// Sends changes to every open map. A browser connects, asks for the whole picture once, and then applies the updates.
/// </summary>
public sealed class CityHub(LiveState live) : Hub
{
    public const string Address = "/hubs/city";
    public const string UpdateEvent = "update";

    public LiveSnapshotDto GetSnapshot() => live.Snapshot();
}
