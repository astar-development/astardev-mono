using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Web.Components.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class ActivityPageShould : WebComponentContext
{
    private static readonly DateTimeOffset queued = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void show_what_the_daemon_reports_for_each_job_as_it_arrives()
    {
        var page = Render<ActivityPage>();
        page.FindAll(".daemon-activity").ShouldBeEmpty();

        page.InvokeAsync(() => Connection.Activities.Add(new ActivityView(Guid.NewGuid(), "OneDrive", ActivityState.InitialIndexing, 183442, 702144, 42.5, 1020, queued, queued, null, false)));

        page.WaitForAssertion(() => page.Find(".daemon-activity .activity-title").TextContent.ShouldBe("Initial check: OneDrive"));
        page.Find(".daemon-activity .activity-progress").TextContent.ShouldBe("183,442 / 702,144 items checked (42.5%)");
    }

    [Fact]
    public void list_the_queued_operations_and_open_one_in_the_details_panel()
    {
        var page = Render<ActivityPage>();

        page.InvokeAsync(() => Connection.Queue = new QueueView(1, 1, 0, 0, [Operation("Pending", "a/one.txt"), Operation("Running", "b/two.txt")], []));

        page.WaitForAssertion(() => page.FindAll("tr.operation-row").Count.ShouldBe(2));
        page.FindAll(".operation-details").ShouldBeEmpty();

        page.FindAll("tr.operation-row")[0].Click();

        page.Find(".operation-details").TextContent.ShouldContain("b/two.txt");
    }

    [Fact]
    public void narrow_the_list_by_path()
    {
        var page = Render<ActivityPage>();
        page.InvokeAsync(() => Connection.Queue = new QueueView(2, 0, 0, 0, [Operation("Pending", "a/one.txt"), Operation("Pending", "b/two.txt")], []));
        page.WaitForAssertion(() => page.FindAll("tr.operation-row").Count.ShouldBe(2));

        page.Find("input.filter-path").Input("b/");

        page.WaitForAssertion(() => page.FindAll("tr.operation-row").ShouldHaveSingleItem().TextContent.ShouldContain("b/two.txt"));
    }

    [Fact]
    public void say_so_when_nothing_is_queued()
    {
        var page = Render<ActivityPage>();

        page.Find("h1").TextContent.ShouldBe("Activity");
        page.Find(".operations-empty").TextContent.ShouldNotBeNullOrWhiteSpace();
    }

    private ConnectionViewModel Connection => Services.GetRequiredService<ConnectionViewModel>();

    private static QueuedOperationView Operation(string status, string path) => new(Guid.NewGuid(), "OneDrive", "UploadFile", status, path, 1024, path.StartsWith('a') ? queued : queued.AddMinutes(1));
}
