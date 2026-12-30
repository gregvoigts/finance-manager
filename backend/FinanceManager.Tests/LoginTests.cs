using System.Net;
using System.Net.Http.Json;

namespace FinanceManager.Tests;

/// <summary>Tests the login, the logout and the session cookie.</summary>
/// <param name="app">The app under test.</param>
public class LoginTests(AppFixture app) : IClassFixture<AppFixture>
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>
    /// The API needs a login, while the web page and its files are served to everyone, so that the login page loads
    /// before anyone has logged in.
    /// </summary>
    [Fact]
    public async Task Api_needs_a_session_while_the_page_and_its_files_do_not()
    {
        HttpClient client = app.CreateClient();

        // No endpoint opts in to protection, so an unknown path shows the default.
        Assert.Equal(
            HttpStatusCode.Unauthorized, (await client.GetAsync("/api/unknown", _cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/konten", _cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/index.html", _cancellationToken)).StatusCode);
    }

    /// <summary>
    /// A login starts a session in a cookie that scripts cannot read and other sites cannot send, and a logout ends it.
    /// </summary>
    [Fact]
    public async Task Login_starts_a_session_and_logout_ends_it()
    {
        await app.CreateLoggedInClientAsync();
        HttpClient client = app.CreateClient();

        HttpResponseMessage login = await client.PostAsJsonAsync(
            "/api/login", new { Name = AppFixture.AdminName, AppFixture.Password }, _cancellationToken);
        string cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"));
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.Contains(
            $"\"userName\":\"{AppFixture.AdminName}\"",
            await client.GetStringAsync("/api/session", _cancellationToken));

        await client.PostAsync("/api/logout", null, _cancellationToken);
        Assert.Equal(
            HttpStatusCode.Unauthorized, (await client.GetAsync("/api/unknown", _cancellationToken)).StatusCode);
    }

    /// <summary>
    /// Wrong or missing credentials are refused without a session cookie, so that a guessed name or password gets no
    /// access.
    /// </summary>
    /// <param name="name">The name to log in with, or null.</param>
    /// <param name="password">The password to log in with, or null.</param>
    [Theory]
    [InlineData(AppFixture.AdminName, "wrong password")]
    [InlineData("nobody", AppFixture.Password)]
    [InlineData(null, null)]
    public async Task Wrong_credentials_are_refused(string? name, string? password)
    {
        await app.CreateLoggedInClientAsync();

        HttpResponseMessage response = await app.CreateClient().PostAsJsonAsync(
            "/api/login", new { Name = name, Password = password }, _cancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }
}
