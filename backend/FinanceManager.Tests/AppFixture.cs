using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FinanceManager.Tests;

/// <summary>
/// Runs the app against its own empty database. Use it as <c>IClassFixture&lt;AppFixture&gt;</c>: test classes run
/// in parallel without seeing each other's data, while tests within a class share the database.
/// </summary>
public sealed class AppFixture(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    private readonly string _database = $"test_{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // The last value wins, so this replaces the default database in the container's connection string.
        builder.UseSetting("ConnectionStrings:Database", $"{postgres.ConnectionString};Database={_database}");
        // Stands in for the built frontend, so tests do not depend on a frontend build.
        builder.UseWebRoot(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
    }
}
