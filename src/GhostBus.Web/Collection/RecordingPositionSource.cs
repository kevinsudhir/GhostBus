using System.Runtime.CompilerServices;
using GhostBus.Core.Recording;

namespace GhostBus.Web.Collection;

/// <summary>Plays a recording as if it were live.</summary>
/// <param name="speed">1 is real time. Null plays without waiting.</param>
/// <param name="warmUp">The first part of the recording, which is always played without waiting.</param>
public sealed class RecordingPositionSource(string path, double? speed, TimeSpan warmUp, TimeProvider time) : IPositionSource
{
    public async IAsyncEnumerable<FeedResult> ReadAsync([EnumeratorCancellation] CancellationToken ct)
    {
        var startedAt = time.GetUtcNow();
        DateTimeOffset? realTimeFrom = null;
        await foreach (var snapshot in RecordingFile.ReadAsync(path, ct))
        {
            realTimeFrom ??= snapshot.TakenAt + warmUp;
            if (speed is { } factor && snapshot.TakenAt > realTimeFrom)
            {
                // Measured from the start, so small delays do not add up over a long recording.
                var due = startedAt + ((snapshot.TakenAt - realTimeFrom.Value) / factor);
                var wait = due - time.GetUtcNow();
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, time, ct);
                }
            }
            else
            {
                startedAt = time.GetUtcNow();
            }

            yield return new FeedResult(snapshot, FeedProblem.None);
        }
    }
}
