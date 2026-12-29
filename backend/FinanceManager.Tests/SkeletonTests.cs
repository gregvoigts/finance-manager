using System.Net;

namespace FinanceManager.Tests;

public class SkeletonTests(AppFixture app) : IClassFixture<AppFixture>
{
    [Fact]
    public async Task Unknown_api_path_is_not_found_instead_of_returning_the_page()
    {
        HttpClient client = await app.CreateLoggedInClientAsync();

        HttpResponseMessage response = await client.GetAsync("/api/unknown", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Page_is_served_for_client_side_routes()
    {
        HttpResponseMessage response = await app.CreateClient().GetAsync("/konten", TestContext.Current.CancellationToken);

        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }
}
