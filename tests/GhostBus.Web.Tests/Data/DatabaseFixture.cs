using GhostBus.Web.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace GhostBus.Web.Tests.Data;

/// <summary>One real database server shared by every test, to save time and memory.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private const string Template = "ready_made";

    // The data is thrown away afterwards, so there is no need to wait for it to reach the disk.
    private readonly PostgreSqlContainer _server = new PostgreSqlBuilder("imresamu/postgis:17-3.5-alpine")
        .WithCommand("-c", "fsync=off", "-c", "full_page_writes=off", "-c", "synchronous_commit=off")
        .Build();

    // Kept open for every test. Docker Desktop on Windows is sometimes slow to accept a new connection.
    private NpgsqlConnection _admin = null!;

    public async Task InitializeAsync()
    {
        await _server.StartAsync();
        _admin = new NpgsqlConnection(ConnectionTo("postgres", pooling: false));
        await _admin.OpenAsync();
        await RunAsync($"CREATE DATABASE {Template}");
        await using var db = new GhostBusDb(OptionsFor(Template, pooling: false));
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _admin.DisposeAsync();
        await _server.DisposeAsync();
    }

    /// <summary>Creates an empty database with the application's tables, by copying one that is ready.</summary>
    public async Task<DbContextOptions<GhostBusDb>> CreateDatabaseAsync()
    {
        var name = $"test_{Guid.NewGuid():N}";
        await RunAsync($"CREATE DATABASE {name} TEMPLATE {Template}");
        return OptionsFor(name);
    }

    private async Task RunAsync(string sql)
    {
        await using var command = new NpgsqlCommand(sql, _admin);
        await command.ExecuteNonQueryAsync();
    }

    private DbContextOptions<GhostBusDb> OptionsFor(string database, bool pooling = true) =>
        new DbContextOptionsBuilder<GhostBusDb>().UseGhostBusDatabase(ConnectionTo(database, pooling)).Options;

    private string ConnectionTo(string database, bool pooling)
    {
        var connection = new NpgsqlConnectionStringBuilder(_server.GetConnectionString())
        {
            Database = database,
            Pooling = pooling,
            Timeout = 60,

            // Every test has its own database, so unused connections would soon reach the server's limit.
            ConnectionIdleLifetime = 5,
            ConnectionPruningInterval = 1,
        };

        // On Windows, "localhost" tries IPv6 first and takes two seconds to give up on every new connection.
        connection.Host = connection.Host == "localhost" ? "127.0.0.1" : connection.Host;
        return connection.ConnectionString;
    }
}

[CollectionDefinition(Name)]
public sealed class SharedDatabase : ICollectionFixture<DatabaseFixture>
{
    public const string Name = "Database";
}
