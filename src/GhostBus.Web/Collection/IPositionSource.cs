namespace GhostBus.Web.Collection;

/// <summary>Where bus positions come from: the live service or a recording.</summary>
public interface IPositionSource
{
    IAsyncEnumerable<FeedResult> ReadAsync(CancellationToken ct);
}
