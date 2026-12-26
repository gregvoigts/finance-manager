using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(FinanceManager.Tests.PostgresFixture))]

namespace FinanceManager.Tests;

/// <summary>One Postgres server for the whole test run; <see cref="AppFixture"/> adds a database per test class.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    // Every test class keeps its own connection pool, so the default of 100 connections could run out.
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithCommand("-c", "max_connections=500")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
