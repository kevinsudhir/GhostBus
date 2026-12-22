using System.Runtime.CompilerServices;
using GhostBus.Core.Geo;

namespace GhostBus.Web.Collection;

/// <summary>Asks for live positions regularly, and less often while the service is having problems.</summary>
public sealed class BodsPositionSource(BodsClient bods, CityArea area, DateTimeOffset until, TimeProvider time) : IPositionSource
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(120);

    public async IAsyncEnumerable<FeedResult> ReadAsync([EnumeratorCancellation] CancellationToken ct)
    {
        var failures = 0;
        while (time.GetUtcNow() < until)
        {
            var result = await bods.GetPositionsAsync(area, time.GetUtcNow(), ct);
            yield return result;

            failures = result.Snapshot.Succeeded ? 0 : failures + 1;
            var wait = failures <= 1 ? Interval : Interval * Math.Pow(2, failures - 1);
            await Task.Delay(wait < LongestWait ? wait : LongestWait, time, ct);
        }
    }
}
