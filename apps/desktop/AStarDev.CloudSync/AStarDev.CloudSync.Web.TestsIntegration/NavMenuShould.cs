using Microsoft.Playwright;

namespace AStarDev.CloudSync.Web.TestsIntegration;

[Collection("Website collection")]
public class NavMenuShould(WebsiteFixture websiteFixture)
{
    private static readonly string[] Links = ["Dashboard", "Queue", "Conflicts", "Activity", "History", "Audit", "Providers", "Classifications", "Search", "Settings"];

    [Fact]
    public async Task list_every_rail_screen()
    {
        var page = await websiteFixture.NewPageAsync();
        try
        {
            await page.GotoAsync(websiteFixture.BaseAddress.AbsoluteUri);

            await Assertions.Expect(page.Locator("nav.rail a.rail-link")).ToHaveCountAsync(Links.Length);
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    [Theory]
    [MemberData(nameof(LinkNames))]
    public async Task reach_the_page_its_link_names(string name)
    {
        var page = await websiteFixture.NewPageAsync();
        try
        {
            await page.GotoAsync(websiteFixture.BaseAddress.AbsoluteUri);

            await page.Locator("nav.rail a.rail-link").Filter(new() { HasText = name }).ClickAsync();

            await Assertions.Expect(page).ToHaveURLAsync(new Uri(websiteFixture.BaseAddress, name.ToLowerInvariant()).AbsoluteUri);
            await PageLoad.ShouldShowAsync(page, name, name);
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    [Fact]
    public async Task reach_the_connection_page_from_its_brand_link()
    {
        var page = await websiteFixture.NewPageAsync();
        try
        {
            await page.GotoAsync(new Uri(websiteFixture.BaseAddress, "dashboard").AbsoluteUri);

            await page.Locator("nav.rail a.brand").ClickAsync();

            await Assertions.Expect(page).ToHaveURLAsync(websiteFixture.BaseAddress.AbsoluteUri);
            await PageLoad.ShouldShowAsync(page, "Daemon connection", "CloudSync");
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    /// <summary>The visible name of each rail link.</summary>
    public static TheoryData<string> LinkNames => [.. Links];
}
