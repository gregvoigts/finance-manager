using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace FinanceManager.Tests;

public class LoginThrottleTests(AppFixture app) : IClassFixture<AppFixture>
{
    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;

    /// <summary>Stands still until the test moves it, so that the speed of the machine does not matter.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _ticks);

        public void Advance(TimeSpan time) => Interlocked.Add(ref _ticks, time.Ticks);
    }

    [Fact]
    public async Task Parallel_guesses_cannot_get_past_the_slowdown_and_the_right_password_works_after_it()
    {
        await app.CreateLoggedInClientAsync();
        var clock = new ManualClock();
        await using WebApplicationFactory<Program> clockedApp = app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(clock)));

        HttpResponseMessage[] responses = await Task.WhenAll(Enumerable.Range(0, 50).Select(i => LogInAsync($"wrong password {i}")));

        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized));
        Assert.Equal(45, responses.Count(r => r.StatusCode == HttpStatusCode.TooManyRequests));

        clock.Advance(TimeSpan.FromSeconds(0.9));
        HttpResponseMessage blocked = await LogInAsync(AppFixture.Password);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(1), blocked.Headers.RetryAfter!.Delta);

        // The next failure after the wait blocks again, for longer.
        clock.Advance(blocked.Headers.RetryAfter!.Delta!.Value);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync("wrong password")).StatusCode);
        blocked = await LogInAsync(AppFixture.Password);
        Assert.Equal(TimeSpan.FromSeconds(2), blocked.Headers.RetryAfter!.Delta);

        clock.Advance(blocked.Headers.RetryAfter!.Delta!.Value);
        Assert.Equal(HttpStatusCode.NoContent, (await LogInAsync(AppFixture.Password)).StatusCode);

        // A success forgets the failures.
        Assert.Equal(HttpStatusCode.Unauthorized, (await LogInAsync("wrong password")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await LogInAsync(AppFixture.Password)).StatusCode);

        Task<HttpResponseMessage> LogInAsync(string password) => clockedApp.CreateClient().PostAsJsonAsync(
            "/api/login", new { Name = AppFixture.AdminName, Password = password }, _cancellationToken);
    }
}
