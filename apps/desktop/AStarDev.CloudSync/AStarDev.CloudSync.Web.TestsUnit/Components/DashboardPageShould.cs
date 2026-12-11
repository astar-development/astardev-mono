using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Dashboard;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class DashboardPageShould : WebComponentContext
{
    private static readonly DateTimeOffset moment = new(2026, 12, 8, 9, 30, 0, TimeSpan.Zero);

    public DashboardPageShould() => Services.AddScoped<IDashboardSource>(_ => new FixedSource(Snapshot(SyncHealth.Critical)));

    [Fact]
    public void say_the_values_are_not_current_until_the_daemon_connects()
    {
        var page = Render<DashboardPage>();

        page.Find("h1").TextContent.ShouldBe("Dashboard");
        page.Find(".dashboard-disconnected").TextContent.ShouldNotBeNullOrWhiteSpace();
        page.Find(".queue-pending").TextContent.ShouldNotContain("1,245");
    }

    [Fact]
    public void show_the_daemon_values_as_soon_as_the_link_comes_up()
    {
        var page = Render<DashboardPage>();

        page.InvokeAsync(() => Services.GetRequiredService<ConnectionViewModel>().State = ConnectionState.Connected);

        page.WaitForAssertion(() => page.Find(".trust-headline").TextContent.ShouldBe("SYNC HAS STOPPED"));
        page.FindAll(".dashboard-disconnected").ShouldBeEmpty();
        page.Find(".queue-pending").TextContent.ShouldContain("1,245");
        page.FindAll(".dashboard-stages li").Count.ShouldBe(Enum.GetValues<ReconciliationStage>().Length);
        page.Find(".dashboard-providers").TextContent.ShouldContain("OneDrive");
        page.Find(".dashboard-activities").TextContent.ShouldContain("Documents/Design.md");
    }

    [Fact]
    public void open_the_activity_screen_through_the_web_navigation()
    {
        var page = Render<DashboardPage>();
        page.InvokeAsync(() => Services.GetRequiredService<ConnectionViewModel>().State = ConnectionState.Connected);
        page.WaitForAssertion(() => page.Find(".trust-headline"));

        page.Find("button.open-activity").Click();

        Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("/activity");
    }

    [Fact]
    public void offer_links_only_to_screens_the_web_ui_has()
    {
        var page = Render<DashboardPage>();
        page.InvokeAsync(() => Services.GetRequiredService<ConnectionViewModel>().State = ConnectionState.Connected);
        page.WaitForAssertion(() => page.Find(".trust-headline"));

        page.FindAll("button.open-queue").ShouldHaveSingleItem();
        page.FindAll("button.open-conflicts").ShouldHaveSingleItem();
        page.FindAll("button.open-providers").ShouldHaveSingleItem();
    }

    [Fact]
    public void speak_spanish_when_the_language_is_spanish()
    {
        UseLanguage("es-ES");

        var page = Render<DashboardPage>();

        page.Find(".attention-heading").TextContent.ShouldBe("Requiere atención");
    }

    [Fact]
    public void show_only_the_up_to_date_summary_when_idle_worded_as_the_desktop_app_words_it()
    {
        Services.AddScoped<IDashboardSource>(_ => new FixedSource(Idle()));
        var page = Render<DashboardPage>();

        page.InvokeAsync(() => Services.GetRequiredService<ConnectionViewModel>().State = ConnectionState.Connected);

        page.WaitForAssertion(() => page.Find(".progress-up-to-date").TextContent.ShouldBe("252,703 items up to date"));
        page.FindAll(".dashboard-stages").ShouldBeEmpty();
        page.FindAll("progress").ShouldBeEmpty();
        page.FindAll(".progress-facts").ShouldBeEmpty();
        page.Find(".progress-last-change").TextContent.ShouldStartWith("Last change synced at ");
        page.Find(".trust-last-checked").TextContent.ShouldEndWith(" ago");
    }

    private static DashboardSnapshot Idle() => new(
        SyncHealth.Healthy,
        new(Option.Some(moment), Option.Some(moment), Option.Some(moment)),
        new(252703, Option.Some(252703L), Option.Some(ReconciliationStage.ExecuteQueue), Option.None<double>(), Option.None<TimeSpan>()),
        [("OneDrive", ProviderHealth.Healthy)],
        new(0, 0, 252703, 0),
        new(0, 0, 0),
        [],
        [],
        DashboardSetup.Ready);

    private static DashboardSnapshot Snapshot(SyncHealth health) => new(
        health,
        new(Option.Some(moment), Option.Some(moment), Option.Some(moment)),
        new(183442, Option.Some(702144L), Option.Some(ReconciliationStage.EnumerateRemoteState), Option.Some(4232d), Option.Some(TimeSpan.FromMinutes(17))),
        [("OneDrive", ProviderHealth.Healthy)],
        new(1245, 8, 181223, 0),
        new(0, 2, 0),
        [(DashboardOperation.Download, "Documents/Design.md")],
        [DashboardEvent.QueueDrained],
        DashboardSetup.Ready);

    private sealed class FixedSource(DashboardSnapshot snapshot) : IDashboardSource
    {
        public Task<Result<DashboardSnapshot, IpcError>> GetSnapshotAsync(CancellationToken cancellationToken)
            => Task.FromResult<Result<DashboardSnapshot, IpcError>>(new Ok<DashboardSnapshot, IpcError>(snapshot));
    }
}
