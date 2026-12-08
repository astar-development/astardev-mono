using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Home;
using AStarDev.CloudSync.Web.Components.Layout;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class StatusBarShould : WebComponentContext
{
    [Fact]
    public void show_the_shared_status_bar_texts_with_an_unknown_health_while_disconnected()
    {
        var bar = Render<StatusBar>();
        var model = Services.GetRequiredService<StatusBarViewModel>();

        bar.Find(".status-connection").TextContent.ShouldBe(model.ConnectionText);
        bar.Find(".status-indicator").ClassList.ShouldContain("trust-unknown");
        bar.Find(".status-indicator").TextContent.ShouldBe(model.ProviderHealth.Text);
        bar.Find(".status-queue").TextContent.ShouldBe(model.QueueActivityText);
        bar.FindAll(".status-paused").ShouldBeEmpty();
    }

    [Fact]
    public void re_render_when_the_connection_changes()
    {
        var bar = Render<StatusBar>();
        var before = bar.Find(".status-connection").TextContent;

        bar.InvokeAsync(() => Services.GetRequiredService<ConnectionViewModel>().State = ConnectionState.Reconnecting);

        bar.WaitForAssertion(() => bar.Find(".status-connection").TextContent.ShouldNotBe(before));
    }
}
