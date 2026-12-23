using System.Net;
using GhostBus.Web.Data;
using GhostBus.Web.Tests.Data;
using GhostBus.Web.Tests.Live;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace GhostBus.Web.Tests;

[Collection(SharedDatabase.Name)]
public sealed class UserInterfaceTests(DatabaseFixture server) : IAsyncLifetime
{
    private readonly DirectoryInfo _built = Directory.CreateTempSubdirectory("ghostbus-ui-");
    private TestApp _app = null!;

    public async Task InitializeAsync()
    {
        await File.WriteAllTextAsync(Path.Combine(_built.FullName, "index.html"), "<title>GhostBus</title>");
        _built.CreateSubdirectory("assets");
        await File.WriteAllTextAsync(Path.Combine(_built.FullName, "assets", "index-abc123.js"), "// The map");
        DbContextOptions<GhostBusDb> database = await server.CreateDatabaseAsync();
        _app = new TestApp(database, (WebHostDefaults.WebRootKey, _built.FullName));
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        _built.Delete(recursive: true);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/replay")]
    [InlineData("/routes/r49/2026-12-23")]
    public async Task Every_page_opens_the_newest_ui(string address)
    {
        var response = await _app.CreateClient().GetAsync(address);

        Assert.Equal("<title>GhostBus</title>", await response.Content.ReadAsStringAsync());
        Assert.True(response.Headers.CacheControl!.NoCache);
        Assert.Contains("default-src 'self'", Assert.Single(response.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task Built_files_can_be_kept_because_their_names_change_with_their_contents()
    {
        var response = await _app.CreateClient().GetAsync("/assets/index-abc123.js");

        Assert.Equal(TimeSpan.FromDays(365), response.Headers.CacheControl!.MaxAge);
    }

    [Theory]
    [InlineData("/api/nothing-here")]
    [InlineData("/assets/missing.js")]
    public async Task Missing_data_and_files_are_not_answered_with_a_page(string address)
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _app.CreateClient().GetAsync(address)).StatusCode);
    }
}
