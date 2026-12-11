using Microsoft.Playwright;

namespace AStarDev.CloudSync.Web.TestsIntegration;

[Collection("Website collection")]
public class PageNotFoundShould(WebsiteFixture websiteFixture)
{
    [Fact]
    public async Task load_the_custom_404_page()
    {
        var page = await websiteFixture.NewPageAsync();
        try
        {
            var response = await page.GotoAsync(new Uri(websiteFixture.BaseAddress, "/this-url-definitely-does-not-exist-12345").AbsoluteUri);
            Assert.NotNull(response);
            Assert.Equal(404, response.Status);

            await page.WaitForSelectorAsync("text=Page not found", new PageWaitForSelectorOptions
            {
                Timeout = 5000
            });

            var content = await page.ContentAsync();
            Assert.Contains("Page not found", content, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("404", content, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Not Found", await page.TitleAsync(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }
}
