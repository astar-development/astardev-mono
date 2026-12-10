using Microsoft.Playwright;
using System.Threading.Tasks;
using Xunit;

namespace AStarDev.CloudSync.Web.TestsIntegration;

public class PageNotFoundTests
{
    private readonly IPlaywright playwright;
    private readonly IBrowser browser;
    private readonly IBrowserContext context;
    private readonly IPage page;

    public PageNotFoundTests()
    {
        playwright = Playwright.CreateAsync().Result;
        browser = playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = false
        }).Result;
        context = browser.NewContextAsync().Result;
        page = context.NewPageAsync().Result;
    }

    [Fact]
    public async Task Should_Display_Page_Not_Found_When_Navigating_To_Invalid_URL()
    {
        await page.GotoAsync("http://localhost:33309/nonexistent-page");

        await page.WaitForSelectorAsync("text=Page not found", new PageWaitForSelectorOptions
        {
            Timeout = 5000
        });

        var pageTitle = await page.TitleAsync();
        Assert.Contains("Not Found", pageTitle);

        var errorMessage = await page.InnerTextAsync("h1");
        Assert.Contains("Page not found", errorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Should_Display_Custom_404_Page()
    {
        await page.GotoAsync("http://localhost:33309/this-url-definitely-does-not-exist-12345");

        var content = await page.ContentAsync();
        Assert.Contains("Page not found", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("404", content, StringComparison.OrdinalIgnoreCase);
    }

    internal async Task DisposeAsync()
    {
        await browser.CloseAsync();
        playwright.Dispose();
    }
}


