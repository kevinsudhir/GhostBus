# 1. One application instead of several services

**Context.** GhostBus collects data, tracks buses, stores history and serves a website. Each could be its own service.

**Decision.** Run them as one ASP.NET Core application, split into folders with clear jobs: `Collection`, `Timetables`, `Running`, `Live` and `History`.

**Why.** There is one city, one team and one stream of data. Every step needs the result of the one before, so separate services would mostly send messages to each other and fail together.

**Alternatives.** A collector service and a web service joined by a message queue. That would let the website run several copies, at the cost of a queue, a second deployment and errors that only happen between services.

**Drawbacks.** Only one copy can run at a time, because the current picture of the city lives in its memory. Showing many cities, or thousands of visitors, would mean moving that picture out, for example into Redis.
