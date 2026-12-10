using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Playwright;

namespace AStarDev.CloudSync.Web.TestsIntegration;

[Collection("Website collection")]
public class PageNotFoundShould(WebsiteFixture websiteFixture)
{
    [Fact]
    public async Task load_the_custom_404_page()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(["ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL=http://localhost:19213"], cancellationToken);

        await using var app = await builder.BuildAsync(cancellationToken);
        await app.StartAsync(cancellationToken);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("CloudSyncWeb", cancellationToken);

        var cloudSyncWebEndpoint = app.GetEndpoint("CloudSyncWeb", "http");
        var response = await websiteFixture.Page.GotoAsync(new Uri(cloudSyncWebEndpoint, "/this-url-definitely-does-not-exist-12345").AbsoluteUri);
        Assert.NotNull(response);
        Assert.Equal(404, response.Status);

        await websiteFixture.Page.WaitForSelectorAsync("text=Page not found", new PageWaitForSelectorOptions
        {
            Timeout = 5000
        });

        var content = await websiteFixture.Page.ContentAsync();
        Assert.Contains("Page not found", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("404", content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Not Found", await websiteFixture.Page.TitleAsync(), StringComparison.OrdinalIgnoreCase);
    }
}
