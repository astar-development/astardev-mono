using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class DiagnosticsPageShould : WebComponentContext
{
    [Fact]
    public void show_the_daemon_and_its_health_checks()
    {
        UseClient(new FakeIpcClient([], available: true)
        {
            DiagnosticsReply = new Ok<DiagnosticsView, IpcError>(new DiagnosticsView(DaemonState.Running, "2.3.4", DateTimeOffset.UtcNow.AddHours(-1), [new HealthCheckView("database", ProviderHealthState.Degraded)]))
        });

        var page = Render<DiagnosticsPage>();

        page.WaitForAssertion(() => page.Find(".diagnostics-summary").TextContent.ShouldContain("2.3.4"));
        page.Find(".diagnostics-summary").TextContent.ShouldContain("Running");
        page.Find(".diagnostics-check").TextContent.ShouldContain("database");
        page.Find(".diagnostics-check .trust-degraded").TextContent.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void say_why_when_the_daemon_is_unreachable()
    {
        var page = Render<DiagnosticsPage>();

        page.WaitForAssertion(() => page.Find(".diagnostics-error").TextContent.ShouldNotBeNullOrWhiteSpace());
    }
}
