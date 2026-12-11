using AStarDev.CloudSync.Web.Components;
using AStarDev.CloudSync.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class AppShould : WebComponentContext
{
    [Fact]
    public void link_the_astar_icon_as_the_favicon()
    {
        Services.AddScoped<CircuitDispatcher>();

        var app = Render<App>();

        var icon = app.Find("head link[rel=icon]");
        icon.GetAttribute("href").ShouldBe("astar-logo.ico");
        icon.GetAttribute("type").ShouldBe("image/x-icon");
    }
}
