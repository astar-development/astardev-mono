using Microsoft.Playwright;

namespace AStarDev.CloudSync.Web.TestsIntegration;

public class WebsiteFixture : IAsyncLifetime
{
    private IPlaywright playwright = null!;
    private IBrowser browser = null!;
    internal IPage Page { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        playwright = await Playwright.CreateAsync();
        browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        var context = await browser.NewContextAsync();
        Page = await context.NewPageAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await browser.CloseAsync();
        playwright.Dispose();
    }
}

[CollectionDefinition("Website collection")]
public class WebsiteCollection : ICollectionFixture<WebsiteFixture> { }
