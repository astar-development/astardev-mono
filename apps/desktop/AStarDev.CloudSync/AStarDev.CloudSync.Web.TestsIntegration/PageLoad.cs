using Microsoft.Playwright;

namespace AStarDev.CloudSync.Web.TestsIntegration;

/// <summary>The shared page-load check: HTTP 200, the expected heading and title, no Blazor error UI and no browser errors.</summary>
internal static class PageLoad
{
    /// <summary>Opens <paramref name="path"/> in a fresh page and checks it loaded cleanly.</summary>
    /// <param name="fixture">The running website.</param>
    /// <param name="path">The address relative to the site root.</param>
    /// <param name="heading">The text of the page's level-one heading.</param>
    /// <param name="title">The document title.</param>
    public static async Task ShouldLoadAsync(WebsiteFixture fixture, string path, string heading, string title)
    {
        var page = await fixture.NewPageAsync();
        try
        {
            var errors = new List<string>();
            page.PageError += (_, error) => errors.Add(error);
            page.Console += (_, message) =>
            {
                if (message.Type == "error")
                {
                    errors.Add(message.Text);
                }
            };

            var response = await page.GotoAsync(new Uri(fixture.BaseAddress, path).AbsoluteUri);

            response.ShouldNotBeNull().Status.ShouldBe(200);
            await ShouldShowAsync(page, heading, title);
            errors.ShouldBeEmpty();
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    /// <summary>Waits for the heading and title, then checks the Blazor error UI is hidden.</summary>
    /// <param name="page">The page to check.</param>
    /// <param name="heading">The text of the page's level-one heading.</param>
    /// <param name="title">The document title.</param>
    public static async Task ShouldShowAsync(IPage page, string heading, string title)
    {
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1, Name = heading, Exact = true })).ToBeVisibleAsync();
        await Assertions.Expect(page).ToHaveTitleAsync(title);
        var errorBar = page.Locator("#blazor-error-ui");
        await Assertions.Expect(errorBar).ToHaveCountAsync(1);
        await Assertions.Expect(errorBar).ToBeHiddenAsync();
    }
}
