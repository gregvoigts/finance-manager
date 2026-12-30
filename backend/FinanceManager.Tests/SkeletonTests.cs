using System.Net;

namespace FinanceManager.Tests;

/// <summary>Tests which paths answer with the web page and which with a not-found answer.</summary>
/// <param name="app">The app under test.</param>
public class SkeletonTests(AppFixture app) : IClassFixture<AppFixture>
{
    /// <summary>
    /// Unknown API paths answer not found and never the web page, so that a client expecting JSON never receives HTML.
    /// </summary>
    [Fact]
    public async Task Unknown_api_path_is_not_found_instead_of_returning_the_page()
    {
        HttpClient client = await app.CreateLoggedInClientAsync();

        HttpResponseMessage response = await client.GetAsync("/api/unknown", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Client-side routes such as <c>/konten</c> serve the web page, so that reloading the browser on them works.
    /// </summary>
    [Fact]
    public async Task Page_is_served_for_client_side_routes()
    {
        HttpResponseMessage response =
            await app.CreateClient().GetAsync("/konten", TestContext.Current.CancellationToken);

        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }
}
