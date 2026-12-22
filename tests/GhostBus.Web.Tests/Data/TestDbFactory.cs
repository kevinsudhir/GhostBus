using GhostBus.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.Tests.Data;

internal sealed class TestDbFactory(DbContextOptions<GhostBusDb> options) : IDbContextFactory<GhostBusDb>
{
    public GhostBusDb CreateDbContext() => new(options);
}
