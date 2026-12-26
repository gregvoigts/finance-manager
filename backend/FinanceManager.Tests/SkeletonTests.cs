using System.Net;

namespace FinanceManager.Tests;

public class SkeletonTests(AppFixture app) : IClassFixture<AppFixture>
{
    private readonly HttpClient _client = app.CreateClient();

    [Fact]
    public async Task App_is_healthy_on_an_empty_database_because_it_migrates_on_startup()
    {
        var response = await _client.GetAsync("/api/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_api_path_is_not_found_instead_of_returning_the_page()
    {
        var client = await app.CreateLoggedInClientAsync();

        var response = await client.GetAsync("/api/unknown", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Page_is_served_for_client_side_routes()
    {
        var response = await _client.GetAsync("/konten", TestContext.Current.CancellationToken);

        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }
}
