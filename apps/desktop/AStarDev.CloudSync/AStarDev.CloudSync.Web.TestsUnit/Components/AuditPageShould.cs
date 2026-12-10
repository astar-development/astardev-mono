using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class AuditPageShould : WebComponentContext
{
    private static AuditEntryView Entry(string type) => new(Guid.NewGuid(), DateTimeOffset.UtcNow, type, Guid.NewGuid(), $"{{\"type\":\"{type}\"}}");

    [Fact]
    public void show_the_entries_and_load_older_ones()
    {
        var asked = new List<GetAudit>();
        UseClient(new FakeIpcClient([], available: true)
        {
            AuditReply = query =>
            {
                asked.Add(query);

                return new Ok<AuditView, IpcError>(new AuditView(2, [Entry(query.Skip == 0 ? "SyncScopeAdded" : "ConflictResolved")]));
            }
        });

        var page = Render<AuditPage>();

        page.WaitForAssertion(() => page.FindAll(".audit-entry").ShouldHaveSingleItem());
        page.Find(".audit-entry").TextContent.ShouldContain("SyncScopeAdded");
        page.Find(".audit-more").Click();
        page.WaitForAssertion(() => page.FindAll(".audit-entry").Count.ShouldBe(2));
        page.FindAll(".audit-entry")[1].TextContent.ShouldContain("ConflictResolved");
        page.FindAll(".audit-more").ShouldBeEmpty();
        asked[^1].Skip.ShouldBe(1);
    }

    [Fact]
    public void download_the_export()
    {
        UseClient(new FakeIpcClient([], available: true) { ExportReply = _ => new Ok<ExportView, IpcError>(new ExportView("a,b\r\n")) });
        var page = Render<AuditPage>();

        page.Find(".audit-export").Click();

        page.WaitForAssertion(() => JSInterop.VerifyInvoke("cloudSync.download").Arguments[0].ShouldBe("audit.csv"));
    }

    [Fact]
    public void show_the_screen_in_the_chosen_language()
    {
        UseLanguage("es-ES");
        UseClient(new FakeIpcClient([], available: true));

        var page = Render<AuditPage>();

        page.Find("h1").TextContent.ShouldBe("Auditoría");
        page.WaitForAssertion(() => page.Find(".audit-empty").TextContent.ShouldNotBe("Nothing has been recorded yet."));
    }

    [Fact]
    public void say_why_when_the_daemon_is_unreachable()
    {
        var page = Render<AuditPage>();

        page.WaitForAssertion(() => page.Find(".audit-error").TextContent.ShouldNotBeNullOrWhiteSpace());
    }
}
