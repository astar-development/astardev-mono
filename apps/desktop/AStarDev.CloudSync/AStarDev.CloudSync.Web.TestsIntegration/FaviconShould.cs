namespace AStarDev.CloudSync.Web.TestsIntegration;

[Collection("Website collection")]
public class FaviconShould(WebsiteFixture websiteFixture)
{
    [Fact]
    public async Task serve_the_astar_icon()
    {
        var page = await websiteFixture.NewPageAsync();
        try
        {
            var response = await page.APIRequest.GetAsync(new Uri(websiteFixture.BaseAddress, "astar-logo.ico").AbsoluteUri);

            response.Status.ShouldBe(200);
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }
}
