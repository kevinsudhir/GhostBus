using GhostBus.Web.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace GhostBus.Web.Tests.Data;

/// <summary>One real database server shared by every test, to save time and memory.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    // The data is thrown away afterwards, so there is no need to wait for it to reach the disk.
    private readonly PostgreSqlContainer _server = new PostgreSqlBuilder("imresamu/postgis:17-3.5-alpine")
        .WithCommand("-c", "fsync=off", "-c", "full_page_writes=off", "-c", "synchronous_commit=off")
        .Build();

    public Task InitializeAsync() => _server.StartAsync();

    public Task DisposeAsync() => _server.DisposeAsync().AsTask();

    /// <summary>Creates an empty database with the application's tables.</summary>
    public async Task<DbContextOptions<GhostBusDb>> CreateDatabaseAsync()
    {
        var name = $"test_{Guid.NewGuid():N}";
        await _server.ExecScriptAsync($"CREATE DATABASE {name}");

        // On Windows, "localhost" tries IPv6 first and takes two seconds to give up on every new connection.
        var connection = new NpgsqlConnectionStringBuilder(_server.GetConnectionString()) { Database = name };
        connection.Host = connection.Host == "localhost" ? "127.0.0.1" : connection.Host;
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
