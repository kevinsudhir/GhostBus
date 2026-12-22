using GhostBus.Web.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace GhostBus.Web.Tests.Data;

/// <summary>One real database server shared by every test, to save time and memory.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _server = new PostgreSqlBuilder("imresamu/postgis:17-3.5-alpine").Build();

    public Task InitializeAsync() => _server.StartAsync();

    public Task DisposeAsync() => _server.DisposeAsync().AsTask();

    /// <summary>Creates an empty database with the application's tables.</summary>
    public async Task<DbContextOptions<GhostBusDb>> CreateDatabaseAsync()
    {
        var name = $"test_{Guid.NewGuid():N}";
        await _server.ExecScriptAsync($"CREATE DATABASE {name}");

        var connection = new NpgsqlConnectionStringBuilder(_server.GetConnectionString()) { Database = name };
        var options = new DbContextOptionsBuilder<GhostBusDb>().UseGhostBusDatabase(connection.ConnectionString).Options;
        await using var db = new GhostBusDb(options);
        await db.Database.MigrateAsync();
        return options;
    }
}

[CollectionDefinition(Name)]
public sealed class SharedDatabase : ICollectionFixture<DatabaseFixture>
{
    public const string Name = "Database";
}
