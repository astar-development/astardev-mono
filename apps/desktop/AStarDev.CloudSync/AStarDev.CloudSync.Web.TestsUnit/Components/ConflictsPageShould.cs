using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Web.Components.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class ConflictsPageShould : WebComponentContext
{
    [Fact]
    public void show_conflicts_and_update_when_the_daemon_reports_them()
    {
        var page = Render<ConflictsPage>();

        page.Find(".conflicts-empty").TextContent.ShouldNotBeNullOrWhiteSpace();

        page.InvokeAsync(() => Connection.ReplaceConflicts(new Dictionary<Guid, ConflictsView>
        {
            [Guid.NewGuid()] = new ConflictsView(1, [Conflict("a.txt")])
        }));

        page.WaitForAssertion(() => page.FindAll("tr.conflict-row").ShouldHaveSingleItem());
        page.Find("tr.conflict-row").TextContent.ShouldContain("a.txt");
    }

    [Fact]
    public void ask_for_confirmation_before_resolving_a_selected_conflict()
    {
        var page = Render<ConflictsPage>();
        page.InvokeAsync(() => Connection.ReplaceConflicts(new Dictionary<Guid, ConflictsView>
        {
            [Guid.NewGuid()] = new ConflictsView(1, [Conflict("a.txt")])
        }));
        page.WaitForAssertion(() => page.FindAll("tr.conflict-row").ShouldHaveSingleItem());

        page.Find("tr.conflict-row input[type=checkbox]").Change(true);
        page.Find(".conflict-actions button").Click();

        page.Find(".conflict-confirmation").TextContent.ShouldContain("Apply");
        page.Find(".conflict-confirmation").TextContent.ShouldContain("conflict");

        page.Find(".confirm-no").Click();
        page.FindAll(".conflict-confirmation").ShouldBeEmpty();
    }

    [Fact]
    public void show_the_four_resolution_actions_when_a_conflict_is_selected()
    {
        var page = Render<ConflictsPage>();
        page.InvokeAsync(() => Connection.ReplaceConflicts(new Dictionary<Guid, ConflictsView>
        {
            [Guid.NewGuid()] = new ConflictsView(1, [Conflict("a.txt")])
        }));
        page.WaitForAssertion(() => page.FindAll("tr.conflict-row").ShouldHaveSingleItem());

        page.FindAll(".conflict-actions button").ShouldAllBe(button => button.HasAttribute("disabled"));
        page.Find("tr.conflict-row").Click();
        page.FindAll(".conflict-actions button").ShouldAllBe(button => !button.HasAttribute("disabled"));
        page.FindAll(".conflict-actions button").Count.ShouldBe(4);
    }

    private ConnectionViewModel Connection => Services.GetRequiredService<ConnectionViewModel>();

    private static ConflictView Conflict(string path) => new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        Guid.NewGuid(),
        "ModifyModify",
        DateTimeOffset.UtcNow.AddHours(-1),
        "Open",
        path,
        new ConflictSideView(path, DateTimeOffset.UtcNow.AddHours(-2), 1024),
        new ConflictSideView(path, DateTimeOffset.UtcNow.AddHours(-1), 2048));
}
