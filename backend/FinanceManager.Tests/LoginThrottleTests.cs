using System.Net;
using System.Net.Http.Json;

namespace FinanceManager.Tests;

public class LoginThrottleTests(AppFixture app) : IClassFixture<AppFixture>
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Parallel_guesses_cannot_get_past_the_slowdown_and_the_right_password_works_after_it()
    {
        await app.CreateLoggedInClientAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 50).Select(i => LogInAsync($"wrong password {i}")));

        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized));
        Assert.Equal(45, responses.Count(r => r.StatusCode == HttpStatusCode.TooManyRequests));

        var blocked = await LogInAsync(AppFixture.Password);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);

        // The next failure after the wait blocks again, for longer.
        await Task.Delay(blocked.Headers.RetryAfter!.Delta!.Value, _cancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync("wrong password")).StatusCode);
        blocked = await LogInAsync(AppFixture.Password);
        Assert.Equal(TimeSpan.FromSeconds(2), blocked.Headers.RetryAfter!.Delta);

        await Task.Delay(blocked.Headers.RetryAfter!.Delta!.Value, _cancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, (await LogInAsync(AppFixture.Password)).StatusCode);

        // A success forgets the failures.
        Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync("wrong password")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await LogInAsync(AppFixture.Password)).StatusCode);
    }

    private Task<HttpResponseMessage> LogInAsync(string password) => app.CreateClient().PostAsJsonAsync(
        "/api/login", new { Name = AppFixture.AdminName, Password = password }, _cancellationToken);
}
