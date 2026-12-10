using Microsoft.Playwright;

namespace AStarDev.CloudSync.Web.TestsIntegration;

public class WebsiteFixture : IAsyncDisposable
{
    private readonly IPlaywright playwright;
    private readonly IBrowser browser;
    private readonly IBrowserContext context;
    internal readonly IPage Page;

    public WebsiteFixture()
    {
        playwright = Playwright.CreateAsync().Result;
        browser = playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = false
        }).Result;
        context = browser.NewContextAsync().Result;
        Page = context.NewPageAsync().Result;
    }

    public async ValueTask DisposeAsync()
    {
        await browser.CloseAsync();
        playwright.Dispose();
    }
}

[CollectionDefinition("Website collection")]
public class WebsiteCollection : ICollectionFixture<WebsiteFixture> { }
