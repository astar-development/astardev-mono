using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class LogsPageShould : WebComponentContext
{
    [Fact]
    public void show_the_entries_and_send_the_filters_on_refresh()
    {
        GetLogs? asked = null;
        UseClient(new FakeIpcClient([], available: true)
        {
            LogsReply = query =>
            {
                asked = query;

                return new Ok<LogsView, IpcError>(new LogsView([new LogEntryView(DateTimeOffset.UtcNow, 3, "Queue", "queue stalled")]));
            }
        });
        var page = Render<LogsPage>();
        page.WaitForAssertion(() => page.FindAll(".log-entry").ShouldHaveSingleItem());
        page.Find(".log-entry").TextContent.ShouldContain("queue stalled");

        page.Find(".logs-level").Change("3");
        page.Find(".logs-text").Input("queue");
        page.Find(".logs-refresh").Click();

        page.WaitForAssertion(() => asked.ShouldBe(new GetLogs(3, default, "queue")));
    }

    [Fact]
    public void say_when_no_entry_matches()
    {
        UseClient(new FakeIpcClient([], available: true));

        var page = Render<LogsPage>();

        page.WaitForAssertion(() => page.Find(".logs-empty").TextContent.ShouldBe("No log entries match."));
    }
}
