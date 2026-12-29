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
/// <param name="postgres">The database server.</param>
public sealed class AppFixture(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    /// <summary>The name of the first user.</summary>
    public const string AdminName = "admin";

    /// <summary>The password of all users.</summary>
    public const string Password = "correct horse";

    /// <summary>The name of the database, which no other fixture uses.</summary>
    private readonly string _database = $"test_{Guid.NewGuid():N}";

    /// <summary>Logs in as the admin, who is set up on first use.</summary>
    /// <returns>A client with the admin's session.</returns>
    public async Task<HttpClient> CreateLoggedInClientAsync()
    {
        HttpClient client = CreateClient();
        HttpResponseMessage setup = await client.PostAsJsonAsync("/api/setup", new { Name = AdminName, Password });
        return setup.StatusCode == HttpStatusCode.Conflict ? await LogInAsync(AdminName) : client;
    }

    /// <summary>Logs in as an existing user whose password is <see cref="Password"/>.</summary>
    /// <param name="name">The user's name.</param>
    /// <param name="host">Another instance of the app that shares this database, or null for this one.</param>
    /// <returns>A new client of that instance with the user's session.</returns>
    public async Task<HttpClient> LogInAsync(string name, WebApplicationFactory<Program>? host = null)
    {
        HttpClient client = (host ?? this).CreateClient();
        (await client.PostAsJsonAsync("/api/login", new { Name = name, Password })).EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>
    /// Adds a further user directly in the database, because the app cannot.
    /// Call it after <see cref="CreateLoggedInClientAsync"/>, which can only set up the first user.
    /// </summary>
    /// <param name="name">The user's name, which must be unique.</param>
    /// <returns>The user's id.</returns>
    public async Task<int> AddUserAsync(string name)
    {
        await using AsyncServiceScope scope = Services.CreateAsyncScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User { Name = name, PasswordHash = Passwords.Hash(Password) };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>Gives a test its own user, because the tests of a class share a database.</summary>
    /// <param name="host">Another instance of the app that shares this database, or null for this one.</param>
    /// <returns>A client of that instance with the new user's session.</returns>
    public async Task<HttpClient> LogInAsNewUserAsync(WebApplicationFactory<Program>? host = null)
    {
        await CreateLoggedInClientAsync();
        string name = Guid.NewGuid().ToString();
        await AddUserAsync(name);
        return await LogInAsync(name, host);
    }

    /// <inheritdoc/>
    /// <remarks>Uses the fixture's own database and a placeholder for the frontend.</remarks>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // The last value wins, so this replaces the default database in the container's connection string.
        builder.UseSetting("ConnectionStrings:Database", $"{postgres.ConnectionString};Database={_database}");
        // Stands in for the built frontend, so tests do not depend on a frontend build.
        builder.UseWebRoot(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
    }
}
