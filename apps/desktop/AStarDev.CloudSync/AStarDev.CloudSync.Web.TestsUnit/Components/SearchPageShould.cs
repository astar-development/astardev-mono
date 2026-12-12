using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.Web.Components.Pages;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Web.TestsUnit.Components;

public sealed class SearchPageShould : WebComponentContext
{
    [Fact]
    public void prompt_for_a_search_without_running_one_when_opened()
    {
        var askedFiles = new List<SearchFiles>();
        var askedGroups = new List<GetDuplicateGroups>();
        var client = new FakeIpcClient([], available: true)
        {
            SearchReply = query =>
            {
                askedFiles.Add(query);

                return new Ok<FileSearchView, IpcError>(new FileSearchView(0, []));
            },
            DuplicateGroupsReply = query =>
            {
                askedGroups.Add(query);

                return new Ok<DuplicateGroupsView, IpcError>(new DuplicateGroupsView(0, 0, 0, []));
            }
        };
        UseClient(client);

        var page = Render<SearchPage>();

        page.WaitForAssertion(() => page.Find(".search-empty").TextContent.ShouldBe("Set your filters and press Search"));
        askedFiles.ShouldBeEmpty();
        askedGroups.ShouldBeEmpty();
    }

    [Fact]
    public void keep_the_last_results_when_opened_again_without_searching()
    {
        var asked = new List<SearchFiles>();
        var client = new FakeIpcClient([], available: true)
        {
            SearchReply = query =>
            {
                asked.Add(query);

                return new Ok<FileSearchView, IpcError>(new FileSearchView(1,
                    [new FileSearchResultView(Guid.NewGuid(), "Photos/online.jpg", 1536, ["Photo"], "Personal", null, "lake")]));
            }
        };
        UseClient(client);
        var first = Render<SearchPage>();
        first.Find(".search-filters button[type=submit]").Click();
        first.WaitForAssertion(() => first.FindAll(".search-result").ShouldHaveSingleItem());

        var again = Render<SearchPage>();

        again.FindAll(".search-result").ShouldHaveSingleItem();
        asked.ShouldHaveSingleItem();
    }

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
        page.Find(".search-filters button[type=submit]").Click();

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
        page.Find(".search-filters button[type=submit]").Click();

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

        page.Find(".search-filters input").Input("holiday");
        page.Find(".search-filters button[type=submit]").Click();

        page.WaitForAssertion(() => asked.ShouldHaveSingleItem().Name.ShouldBe("holiday"));
    }

    [Fact]
    public void search_the_account_chosen_in_the_dropdown()
    {
        var asked = new List<SearchFiles>();
        var work = Guid.NewGuid();
        var client = new FakeIpcClient([], available: true)
        {
            AccountsReply = new Ok<AccountsView, IpcError>(new AccountsView([new AccountView(work, "work@example.com", "OneDrive", AccountState.Connected)])),
            SearchReply = query =>
            {
                asked.Add(query);

                return new Ok<FileSearchView, IpcError>(new FileSearchView(0, []));
            }
        };
        UseClient(client);
        var page = Render<SearchPage>();
        page.WaitForAssertion(() => page.FindAll(".search-filters select option").Select(option => option.TextContent).ShouldContain("work@example.com"));

        page.Find(".search-filters select").Change(work.ToString());
        page.Find(".search-filters button[type=submit]").Click();

        page.WaitForAssertion(() => asked.ShouldHaveSingleItem().AccountId.ShouldBe(work));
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
