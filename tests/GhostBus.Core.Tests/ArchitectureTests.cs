using GhostBus.Core.Geo;

namespace GhostBus.Core.Tests;

public class ArchitectureTests
{
    private static readonly string[] ForbiddenPrefixes =
        ["Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Npgsql"];

    [Fact]
    public void Core_does_not_reference_web_or_database_packages()
    {
        var forbidden = typeof(RouteLine).Assembly.GetReferencedAssemblies()
            .Select(assembly => assembly.Name!)
            .Where(name => ForbiddenPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)));

        Assert.Empty(forbidden);
    }
}
