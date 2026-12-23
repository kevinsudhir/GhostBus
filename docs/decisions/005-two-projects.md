# 5. Two projects instead of four

**Context.** Many .NET solutions start with Domain, Application, Infrastructure and Web projects.

**Decision.** Use two. `GhostBus.Core` holds the rules and depends on nothing outside .NET except a CSV reader. `GhostBus.Web` holds everything that touches the outside world: the database, the bus feed and the API.

**Why.** The separation that matters is between rules and the outside world, and a test checks that Core never refers to the web or database libraries. An Application layer would mostly pass calls along. For the same reason there is no generic repository over EF Core, which already is one.

**Alternatives.** Four projects would suit a larger team, or several applications sharing the same use cases.

**Drawbacks.** Nothing but review stops web code from mixing database and HTTP work. The folders in `GhostBus.Web` would be the place to split it.
