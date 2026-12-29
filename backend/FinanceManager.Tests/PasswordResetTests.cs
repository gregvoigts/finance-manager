using System.Net;
using System.Net.Http.Json;
using FinanceManager.Auth;
using FinanceManager.Data;
using Microsoft.Extensions.DependencyInjection;

namespace FinanceManager.Tests;

/// <summary>Tests the password reset of the admin.</summary>
/// <param name="app">The app under test.</param>
public class PasswordResetTests(AppFixture app) : IClassFixture<AppFixture>
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>
    /// A password reset ends the admin's sessions but no other user's, so that resetting the admin's password does not
    /// log out the other users.
    /// </summary>
    [Fact]
    public async Task Reset_changes_the_admins_password_and_ends_only_their_sessions()
    {
        HttpClient admin = await app.CreateLoggedInClientAsync();
        await app.AddUserAsync("other");
        HttpClient other = await app.LogInAsync("other");

        await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
        {
            AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(AppFixture.AdminName, await PasswordReset.ResetAsync(db, "new password"));
        }

        // Without a session the unknown path is unauthorized, with one it is not found.
        Assert.Equal(
            HttpStatusCode.Unauthorized, (await admin.GetAsync("/api/unknown", _cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync("/api/unknown", _cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync(AppFixture.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await LogInAsync("new password")).StatusCode);
    }

    /// <summary>Tries to log in as the admin.</summary>
    /// <param name="password">The password to try.</param>
    /// <returns>The response of the login.</returns>
    private Task<HttpResponseMessage> LogInAsync(string password) => app.CreateClient().PostAsJsonAsync(
        "/api/login", new { Name = AppFixture.AdminName, Password = password }, _cancellationToken);
}
