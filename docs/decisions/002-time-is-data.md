# 2. Time is passed in, never read from the clock

**Context.** Almost every rule depends on time: how late a bus is, how long two buses have been together, whether a trip should have started.

**Decision.** `GhostBus.Core` never asks what time it is. Every batch of positions carries the time it was taken, and that is the only time the rules know.

**Why.**

- Tests need no waiting and no fake clock.
- A recording gives exactly the same alerts at 1x and at 60x speed. A test proves it.
- After a restart, the application rebuilds its state by running the last three hours again, which takes seconds.

**Alternatives.** .NET's `TimeProvider` can be replaced in tests, and the web project uses it. In the rules it would still allow a mix of "now" and the time of the data, which are up to a minute apart.

**Drawbacks.** Nothing happens between batches. If data stops arriving, the collector must still send an empty batch so that the rules notice the gap.
