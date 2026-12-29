using System.Net;
using System.Net.Http.Json;

namespace FinanceManager.Tests;

/// <summary>Tests the one-time setup of the first user.</summary>
/// <param name="app">The app under test.</param>
public class SetupTests(AppFixture app) : IClassFixture<AppFixture>
{
    /// <summary>
    /// Only one user can be set up, even when many setup requests arrive at once, because there is exactly one admin.
    /// </summary>
    [Fact]
    public async Task Only_one_of_many_simultaneous_setups_creates_a_user_and_later_ones_are_refused()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        HttpClient client = app.CreateClient();

        HttpResponseMessage invalid = await client.PostAsJsonAsync(
            "/api/setup", new { Name = "a", Password = "short" }, cancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Contains("\"setupRequired\":true", await client.GetStringAsync("/api/session", cancellationToken));

        HttpResponseMessage[] responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(i =>
            app.CreateClient().PostAsJsonAsync(
                "/api/setup", new { Name = $"user{i}", AppFixture.Password }, cancellationToken)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(9, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        HttpResponseMessage late = await client.PostAsJsonAsync(
            "/api/setup", new { Name = "late", AppFixture.Password }, cancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Contains("\"setupRequired\":false", await client.GetStringAsync("/api/session", cancellationToken));
    }
}
