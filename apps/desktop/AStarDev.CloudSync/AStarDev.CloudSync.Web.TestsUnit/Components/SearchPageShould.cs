using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class SearchPageShould : WebComponentContext
{
    [Fact]
    public void show_search_results_and_request_local_thumbnails()
    {
        var client = new FakeIpcClient([], available: true)
        {
            SearchReply = _ => new Ok<FileSearchView, IpcError>(new FileSearchView(1,
                [new FileSearchResultView(Guid.NewGuid(), "Photos/My photo.jpg", 1536, ["Photo"], "Personal", "/root/My photo.jpg", "beach")]))
        };
        UseClient(client);

        var page = Render<SearchPage>();

        page.WaitForAssertion(() => page.FindAll(".search-result").ShouldHaveSingleItem());
        page.Find(".search-result-name").TextContent.ShouldBe("My photo.jpg");
        page.Find(".search-thumbnail img").GetAttribute("src")
            .ShouldBe($"/api/search/thumbnail?path={Uri.EscapeDataString("/root/My photo.jpg")}");
        page.Find(".search-thumbnail img").GetAttribute("alt").ShouldBe("My photo.jpg");

        page.Find(".search-thumbnail img").TriggerEvent("onerror", new EventArgs());

        page.Find(".search-thumbnail").TextContent.ShouldBe("beach");
    }

    [Fact]
    public void show_the_term_when_a_result_has_no_local_image()
    {
        var client = new FakeIpcClient([], available: true)
        {
            SearchReply = _ => new Ok<FileSearchView, IpcError>(new FileSearchView(1,
                [new FileSearchResultView(Guid.NewGuid(), "Photos/online.jpg", 1536, ["Photo"], "Personal", null, "lake")]))
        };
        UseClient(client);

        var page = Render<SearchPage>();

        page.WaitForAssertion(() => page.Find(".search-thumbnail").TextContent.ShouldBe("lake"));
        page.FindAll(".search-thumbnail img").ShouldBeEmpty();
    }

    [Fact]
    public void submit_the_search_filters_from_the_form()
    {
        var asked = new List<SearchFiles>();
        var client = new FakeIpcClient([], available: true)
        {
            SearchReply = query =>
            {
                asked.Add(query);

                return new Ok<FileSearchView, IpcError>(new FileSearchView(0, []));
            }
        };
        UseClient(client);
        var page = Render<SearchPage>();
        page.WaitForAssertion(() => asked.ShouldHaveSingleItem());

        page.Find(".search-filters input").Input("holiday");
        page.Find(".search-filters button[type=submit]").Click();

        page.WaitForAssertion(() => asked.Count.ShouldBe(2));
        asked[^1].Name.ShouldBe("holiday");
    }

    [Fact]
    public void show_duplicate_groups_and_ask_before_removing_chosen_copies()
    {
        var client = new FakeIpcClient([], available: true)
        {
            DuplicateGroupsReply = _ => new Ok<DuplicateGroupsView, IpcError>(new DuplicateGroupsView(1, 1536, 0,
            [
                new DuplicateGroupView(Guid.NewGuid(), "Personal", 1536, "hash", 2, 1536,
                [
                    new DuplicateCopyView(Guid.NewGuid(), "Photos/a.jpg", "/root/Photos/a.jpg", ["Photo"], "beach"),
                    new DuplicateCopyView(Guid.NewGuid(), "Photos/b.jpg", "/root/Photos/b.jpg", ["Photo"], "beach")
                ])
            ]))
        };
        UseClient(client);

        var page = Render<SearchPage>();
        page.Find(".search-duplicates-toggle").Change(true);

        page.WaitForAssertion(() => page.FindAll(".duplicate-group").ShouldHaveSingleItem());
        page.Find(".duplicate-copy input").Change(true);
        page.Find(".duplicate-remove").Click();

        page.Find(".duplicate-removal-confirmation").TextContent.ShouldContain("Move 1 file (1.5 KiB) to the trash?");
        client.Sent.ShouldBeEmpty();
    }
}
