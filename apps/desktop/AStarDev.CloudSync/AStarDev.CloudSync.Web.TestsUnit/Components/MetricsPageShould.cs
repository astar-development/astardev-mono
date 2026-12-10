using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class MetricsPageShould : WebComponentContext
{
    [Fact]
    public void show_each_instrument_with_its_latest_value()
    {
        UseClient(new FakeIpcClient([], available: true)
        {
            MetricsReply = _ => new Ok<MetricsView, IpcError>(new MetricsView([new MetricSampleView("cloudsync.queue.pending", DateTimeOffset.UtcNow, 3, "{operation}")]))
        });

        var page = Render<MetricsPage>();

        page.WaitForAssertion(() => page.FindAll(".metric-row").ShouldHaveSingleItem());
        page.Find(".metric-row").TextContent.ShouldContain("cloudsync.queue.pending");
    }

    [Fact]
    public void say_when_nothing_was_recorded()
    {
        UseClient(new FakeIpcClient([], available: true));

        var page = Render<MetricsPage>();

        page.WaitForAssertion(() => page.Find(".metrics-empty").TextContent.ShouldBe("No metrics have been recorded yet."));
    }
}
