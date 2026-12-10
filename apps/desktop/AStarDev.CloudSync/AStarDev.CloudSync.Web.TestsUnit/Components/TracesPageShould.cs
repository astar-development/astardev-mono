using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class TracesPageShould : WebComponentContext
{
    private const string Trace = "4bf92f3577b34da6a3ce929d0e0e4736";

    [Fact]
    public void show_the_spans_and_send_the_trace_id_on_refresh()
    {
        GetTraces? asked = null;
        UseClient(new FakeIpcClient([], available: true)
        {
            TracesReply = query =>
            {
                asked = query;

                return new Ok<TracesView, IpcError>(new TracesView([new SpanView(Trace, "00f067aa0ba902b7", "", "daemon.handle", DateTimeOffset.UtcNow, 12.5, true, "Failed")]));
            }
        });
        var page = Render<TracesPage>();
        page.WaitForAssertion(() => page.FindAll(".trace-span").ShouldHaveSingleItem());
        page.Find(".trace-span").TextContent.ShouldContain("daemon.handle");
        page.Find(".trace-span .trace-detail").TextContent.ShouldBe("Failed");

        page.Find(".traces-id").Input(Trace);
        page.Find(".traces-refresh").Click();

        page.WaitForAssertion(() => asked.ShouldBe(new GetTraces(default, Trace)));
    }

    [Fact]
    public void say_when_no_span_matches()
    {
        UseClient(new FakeIpcClient([], available: true));

        var page = Render<TracesPage>();

        page.WaitForAssertion(() => page.Find(".traces-empty").TextContent.ShouldBe("No spans match."));
    }
}
