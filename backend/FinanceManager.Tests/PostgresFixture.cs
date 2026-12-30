using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(FinanceManager.Tests.PostgresFixture))]

namespace FinanceManager.Tests;

/// <summary>
/// One Postgres server for the whole test run. <see cref="AppFixture"/> adds a database for each test class.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    // Every test class keeps its own connection pool, so the default of 100 connections could run out.
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithCommand("-c", "max_connections=500")
        .Build();

    /// <summary>The connection string of the server, which names a default database.</summary>
    public string ConnectionString => _container.GetConnectionString();

    /// <summary>Starts the server before the first test.</summary>
    /// <returns>A task that completes when the server runs.</returns>
    public async ValueTask InitializeAsync() => await _container.StartAsync();

    /// <summary>Stops the server and removes its container after the last test.</summary>
    /// <returns>A task that completes when the container is removed.</returns>
    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
