# 3. Saying "unclear" instead of guessing

**Context.** A missing bus and a broken tracker look the same in the data. Calling a service missing when it ran would be unfair to the operator and would make the map worthless.

**Decision.** A trip is a *possible ghost* only when nothing else explains the missing bus. It becomes *unclear* when:

- a bus without a known trip has recently followed the same route,
- there was a gap in the data after the trip was due, or
- fewer than half of the operator's recent trips can be seen, which suggests a data problem.

Unclear trips are counted separately and never as ghosts. The wording is always "possible ghost" or "no sign of this bus", never "cancelled".

**Alternatives.** Showing a percentage of confidence. It would look precise, but there is no source of truth to calculate it from.

**Drawbacks.** Some real ghosts are reported as unclear. That is the better mistake to make.
