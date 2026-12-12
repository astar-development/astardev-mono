using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Search;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Search;

public sealed class SearchViewModelDuplicatesShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task show_groups_most_wasted_first_with_the_wasted_total_and_the_unhashed_count()
    {
        var account = Guid.NewGuid();
        var askedGroups = new List<GetDuplicateGroups>();
        var askedCopies = new List<GetDuplicateCopies>();
        var client = new FakeIpcClient([], available: true)
        {
            DuplicateGroupsReply = query =>
            {
                askedGroups.Add(query);

                return new Ok<DuplicateGroupsView, IpcError>(new DuplicateGroupsView(1, 3072, 4, [new DuplicateGroupView(account, "me@example.com", 1536, "hash", 3, 3072, [Copy("a/photo.jpg"), Copy("b/photo.jpg")])]));
            },
            DuplicateCopiesReply = query =>
            {
                askedCopies.Add(query);

                return new Ok<DuplicateCopiesView, IpcError>(new DuplicateCopiesView(3, [Copy("c/photo.jpg")]));
            }
        };
        using var host = Create(client);
        var screen = host.Screen<SearchViewModel>();
        await screen.OpenAsync(Token);

        await TurnOnAsync(screen);

        (screen.Id, screen.Title, screen.DuplicatesOnlyLabel).ShouldBe((ScreenId.Search, "Search", "Duplicates only"));
        Enum.GetNames<ScreenId>().ShouldNotContain("Duplicates");
        var sent = askedGroups.ShouldHaveSingleItem();
        (sent.Skip, sent.Take, sent.CopyTake).ShouldBe((0, 20, 5));
        var group = screen.Groups.ShouldHaveSingleItem();
        group.Heading.ShouldBe("3 copies of 1.5 KiB, 3.0 KiB wasted");
        group.AccountName.ShouldBe("me@example.com");
        group.Copies.Select(copy => (copy.Name, copy.Path, copy.ImagePath)).ShouldBe([("photo.jpg", "a/photo.jpg", "/root/a/photo.jpg"), ("photo.jpg", "b/photo.jpg", "/root/b/photo.jpg")]);
        group.CanShowMoreCopies.ShouldBeTrue();
        screen.Summary.ShouldBe("1–1 of 1 group, 3.0 KiB wasted");
        screen.UnhashedText.ShouldBe("4 files on disk have no hash yet, so they are not checked.");
        (screen.IsEmpty, screen.EmptyText).ShouldBe((false, "No duplicate files found."));
        screen.Results.ShouldBeEmpty();

        await group.ShowMoreCopiesCommand.ExecuteAsync(null);

        (askedCopies.ShouldHaveSingleItem().AccountId, askedCopies[0].Size, askedCopies[0].Hash, askedCopies[0].Skip, askedCopies[0].Take).ShouldBe((account, 1536L, "hash", 2, 100));
        group.Copies.Select(copy => copy.Path).ShouldBe(["a/photo.jpg", "b/photo.jpg", "c/photo.jpg"]);
        group.CanShowMoreCopies.ShouldBeFalse();
    }

    [Fact]
    public async Task apply_every_search_filter_to_the_copies()
    {
        var photo = Guid.NewGuid();
        var asked = new List<GetDuplicateGroups>();
        var client = new FakeIpcClient([], available: true)
        {
            SearchCategoriesReply = new Ok<SearchCategoriesView, IpcError>(new SearchCategoriesView([new SearchCategoryView(Guid.NewGuid(), "Photo", [new SearchTermView(Guid.NewGuid(), "lake", 2), new SearchTermView(photo, "photo", 1)])])),
            DuplicateGroupsReply = query =>
            {
                asked.Add(query);

                return new Ok<DuplicateGroupsView, IpcError>(new DuplicateGroupsView(40, 0, 0, []));
            }
        };
        using var host = Create(client);
        var screen = host.Screen<SearchViewModel>();
        await screen.OpenAsync(Token);
        screen.NameFilter = "  holiday ";
        screen.TermFilter = " paris ";
        screen.LargerThan = "1.5";
        screen.LargerThanUnit = SearchSizeUnit.MiB;
        screen.SmallerThan = "2";
        screen.SmallerThanUnit = SearchSizeUnit.GiB;
        screen.Categories[0].Terms[1].IsSelected = true;
        screen.IncludeFolders = true;
        screen.TermInsideWords = true;

        await TurnOnAsync(screen);

        var sent = asked[^1];
        (sent.Name, sent.Term, sent.MinimumSize, sent.SmallerThan, sent.Skip).ShouldBe(("holiday", "paris", 1572865L, 2147483648L, 0));
        (sent.IncludeFolders, sent.TermInsideWords).ShouldBe((true, true));
        sent.TermIds.ShouldBe([photo]);

        await screen.NextPageCommand.ExecuteAsync(null);

        asked[^1].ShouldBe(sent with { Skip = 20 });
        screen.CanGoPrevious.ShouldBeTrue();

        screen.LargerThan = "lots";
        await screen.SearchCommand.ExecuteAsync(null);

        asked[^1].Skip.ShouldBe(20);
        screen.ErrorMessage.ShouldBe("Enter each size as a number of zero or more.");
    }

    [Fact]
    public async Task match_only_copies_strictly_larger_than_the_typed_size_as_files_do()
    {
        var asked = new List<GetDuplicateGroups>();
        var client = new FakeIpcClient([], available: true)
        {
            DuplicateGroupsReply = query =>
            {
                asked.Add(query);

                return new Ok<DuplicateGroupsView, IpcError>(new DuplicateGroupsView(0, 0, 0, []));
            }
        };
        using var host = Create(client);
        var screen = host.Screen<SearchViewModel>();
        await screen.OpenAsync(Token);
        screen.LargerThan = "1";
        screen.LargerThanUnit = SearchSizeUnit.KiB;

        await TurnOnAsync(screen);

        asked[^1].MinimumSize.ShouldBe(1025L);

        screen.LargerThan = string.Empty;
        await screen.SearchCommand.ExecuteAsync(null);

        asked[^1].MinimumSize.ShouldBeNull();
    }

    [Fact]
    public async Task turn_off_the_sorts_and_show_files_again_once_turned_off()
    {
        var files = new List<SearchFiles>();
        var client = new FakeIpcClient([], available: true)
        {
            SearchReply = query =>
            {
                files.Add(query);

                return new Ok<FileSearchView, IpcError>(new FileSearchView(1, [new FileSearchResultView(Guid.NewGuid(), "a.txt", 1, [], "me@example.com", null, null)]));
            },
            DuplicateGroupsReply = _ => Groups(Group(2, Copy("a/photo.jpg"), Copy("b/photo.jpg")))
        };
        using var host = Create(client);
        var screen = host.Screen<SearchViewModel>();
        await screen.OpenAsync(Token);

        await TurnOnAsync(screen);

        (screen.SortByNameCommand.CanExecute(null), screen.SortBySizeCommand.CanExecute(null), screen.SortByCategoryCommand.CanExecute(null)).ShouldBe((false, false, false));
        screen.Groups.ShouldHaveSingleItem();
        screen.Results.ShouldBeEmpty();

        screen.DuplicatesOnly = false;
        await screen.SearchCommand.ExecutionTask.ShouldNotBeNull();

        screen.SortByNameCommand.CanExecute(null).ShouldBeTrue();
        screen.Results.ShouldHaveSingleItem();
        screen.Groups.ShouldBeEmpty();
        (screen.Summary, screen.UnhashedText).ShouldBe(("1–1 of 1 file", null));
        files.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task keep_the_last_copy_unselectable()
    {
        var client = new FakeIpcClient([], available: true) { DuplicateGroupsReply = _ => Groups(Group(2, Copy("a/photo.jpg"), Copy("b/photo.jpg")), Group(3, Copy("c/doc.txt"), Copy("d/doc.txt"))) };
        using var host = Create(client);
        var screen = host.Screen<SearchViewModel>();
        await screen.OpenAsync(Token);
        await TurnOnAsync(screen);
        var pair = screen.Groups[0].Copies;
        var partlyRead = screen.Groups[1].Copies;

        pair[0].IsSelected = true;
        pair[1].IsSelected = true;
        partlyRead[0].IsSelected = true;
        partlyRead[1].IsSelected = true;

        (pair[0].IsSelected, pair[1].IsSelected).ShouldBe((true, false));
        (pair[0].CanSelect, pair[1].CanSelect).ShouldBe((true, false));
        (partlyRead[0].IsSelected, partlyRead[1].IsSelected).ShouldBe((true, true));

        pair[0].IsSelected = false;

        pair[1].CanSelect.ShouldBeTrue();
    }

    [Fact]
    public async Task send_nothing_when_the_confirmation_is_cancelled()
    {
        var client = new FakeIpcClient([], available: true) { DuplicateGroupsReply = _ => Groups(Group(2, Copy("a/photo.jpg"), Copy("b/photo.jpg"))) };
        using var host = Create(client);
        var screen = host.Screen<SearchViewModel>();
        await screen.OpenAsync(Token);
        await TurnOnAsync(screen);
        screen.Groups[0].Copies[0].IsSelected = true;

        screen.RequestRemovalCommand.Execute(null);

        screen.IsConfirmingRemoval.ShouldBeTrue();
        screen.RemovalConfirmationText.ShouldBe("Move 1 file (1.5 KiB) to the trash? It will also be deleted from OneDrive.");

        screen.CancelRemovalCommand.Execute(null);
        await screen.ConfirmRemovalCommand.ExecuteAsync(null);

        screen.IsConfirmingRemoval.ShouldBeFalse();
        client.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task send_the_chosen_copies_and_show_what_happened()
    {
        var removed = Copy("a/photo.jpg");
        var client = new FakeIpcClient([], available: true)
        {
            DuplicateGroupsReply = _ => Groups(Group(2, removed, Copy("b/photo.jpg"))),
            DuplicateRemovalReply = _ => new Ok<DuplicateRemovalView, IpcError>(new DuplicateRemovalView([new DuplicateCopyRemovalView(removed.ItemId, removed.Path, DuplicateRemovalOutcome.TrashFailed, "no trash here")]))
        };
        using var host = Create(client);
        var screen = host.Screen<SearchViewModel>();
        await screen.OpenAsync(Token);
        await TurnOnAsync(screen);
        screen.Groups[0].Copies[0].IsSelected = true;
        screen.RequestRemovalCommand.Execute(null);

        await screen.ConfirmRemovalCommand.ExecuteAsync(null);

        var command = client.Sent.ShouldHaveSingleItem().ShouldBeOfType<RemoveDuplicateCopies>();
        var group = command.Groups.ShouldHaveSingleItem();
        (group.Size, group.Hash, group.ItemIds.Single()).ShouldBe((1536L, "hash", removed.ItemId));
        screen.RemovalResults.ShouldBe(["photo.jpg: not removed, the trash refused it (no trash here)"]);
        screen.Groups[0].Copies.ShouldAllBe(copy => !copy.IsSelected);
    }

    [Fact]
    public async Task disable_removal_off_linux_and_say_why()
    {
        var client = new FakeIpcClient([], available: true)
        {
            DuplicateGroupsReply = _ => Groups(Group(2, Copy("a/photo.jpg"), Copy("b/photo.jpg"))),
            DuplicateRemovalSupportReply = new Ok<DuplicateRemovalSupportView, IpcError>(new DuplicateRemovalSupportView(DuplicateRemovalSupport.NotLinux))
        };
        using var host = Create(client);
        var screen = host.Screen<SearchViewModel>();
        await screen.OpenAsync(Token);
        await TurnOnAsync(screen);
        screen.Groups[0].Copies[0].IsSelected = true;

        screen.RequestRemovalCommand.Execute(null);

        screen.Groups.ShouldHaveSingleItem();
        screen.CanRemove.ShouldBeFalse();
        screen.RemovalUnavailableText.ShouldBe("Removing copies is supported on Linux only.");
        screen.IsConfirmingRemoval.ShouldBeFalse();
        client.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task keep_the_last_groups_when_opened_again_without_searching()
    {
        var asked = new List<GetDuplicateGroups>();
        var client = new FakeIpcClient([], available: true)
        {
            DuplicateGroupsReply = query =>
            {
                asked.Add(query);

                return Groups(Group(2, Copy("a/photo.jpg"), Copy("b/photo.jpg")));
            }
        };
        using var host = Create(client);
        var screen = host.Screen<SearchViewModel>();
        await screen.OpenAsync(Token);
        await TurnOnAsync(screen);

        await screen.OpenAsync(Token);

        asked.ShouldHaveSingleItem();
        screen.Groups.ShouldHaveSingleItem();
    }

    private static async Task TurnOnAsync(SearchViewModel screen)
    {
        screen.DuplicatesOnly = true;
        await screen.SearchCommand.ExecutionTask.ShouldNotBeNull();
    }

    private static Ok<DuplicateGroupsView, IpcError> Groups(params DuplicateGroupView[] groups) => new(new DuplicateGroupsView(groups.Length, 0, 0, groups));

    private static DuplicateGroupView Group(int copyCount, params DuplicateCopyView[] copies) => new(Guid.NewGuid(), "me@example.com", 1536, "hash", copyCount, 1536L * (copyCount - 1), copies);

    private static DuplicateCopyView Copy(string path) => new(Guid.NewGuid(), path, "/root/" + path, ["Photo"], null);

    private static IHost Create(FakeIpcClient client) => OperationScreensHost.Create(client);
}
