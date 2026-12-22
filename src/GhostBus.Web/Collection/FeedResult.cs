using GhostBus.Core.Recording;

namespace GhostBus.Web.Collection;

public enum FeedProblem
{
    None,
    KeyRejected,
    Unavailable,
    BadResponse,
}

public sealed record FeedResult(FeedSnapshot Snapshot, FeedProblem Problem);
