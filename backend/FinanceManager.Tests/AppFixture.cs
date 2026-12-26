using System.Net;
using System.Net.Http.Json;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FinanceManager.Tests;

/// <summary>
/// Runs the app against its own empty database. Use it as <c>IClassFixture&lt;AppFixture&gt;</c>: test classes run
/// in parallel without seeing each other's data, while tests within a class share the database.
/// </summary>
public sealed class AppFixture(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    public const string AdminName = "admin";
    public const string Password = "correct horse";

    private readonly string _database = $"test_{Guid.NewGuid():N}";

    /// <summary>A client logged in as the admin, who is set up on first use.</summary>
    public async Task<HttpClient> CreateLoggedInClientAsync()
    {
        var client = CreateClient();
        var setup = await client.PostAsJsonAsync("/api/setup", new { Name = AdminName, Password });
        return setup.StatusCode == HttpStatusCode.Conflict ? await LogInAsync(AdminName) : client;
    }

    /// <summary>A new client logged in as an existing user whose password is <see cref="Password"/>.</summary>
    public async Task<HttpClient> LogInAsync(string name)
    {
        var client = CreateClient();
        (await client.PostAsJsonAsync("/api/login", new { Name = name, Password })).EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>
    /// Adds a further user directly in the database, because the app cannot, and returns its id.
    /// Call it after <see cref="CreateLoggedInClientAsync"/>, which can only set up the first user.
    /// </summary>
    public async Task<int> AddUserAsync(string name)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User { Name = name, PasswordHash = Passwords.Hash(Password) };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>Gives a test its own user, because the tests of a class share a database.</summary>
    public async Task<HttpClient> LogInAsNewUserAsync()
    {
        await CreateLoggedInClientAsync();
        var name = Guid.NewGuid().ToString();
        await AddUserAsync(name);
        return await LogInAsync(name);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // The last value wins, so this replaces the default database in the container's connection string.
        builder.UseSetting("ConnectionStrings:Database", $"{postgres.ConnectionString};Database={_database}");
        // Stands in for the built frontend, so tests do not depend on a frontend build.
        builder.UseWebRoot(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
    }
}
