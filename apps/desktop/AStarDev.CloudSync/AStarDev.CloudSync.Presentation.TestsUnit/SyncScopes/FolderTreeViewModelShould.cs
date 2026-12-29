using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Application;
using AStarDev.CloudSync.Presentation.SyncScopes;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.TestsUnit.SyncScopes;

public sealed class FolderTreeViewModelShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static FolderTreeViewModel TreeOf(Func<IIpcClient> client) => new(client, new ScopeSelectionViewModel(client, new FakeFolderPicker(null)) { AccountId = FakeIpcClient.KnownAccount });

    [Fact]
    public async Task load_children_when_a_node_expands()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = query => query.ParentId is null ? Folders(("docs", "Documents")) : Folders(("r", "Reports"), ("t", "Taxes")) };
        var tree = TreeOf(() => client);
        await tree.RefreshAsync(Token);
        var documents = tree.Roots[0];
        documents.Children.ShouldHaveSingleItem().Kind.ShouldBe(FolderRowKind.Loading);
        client.FolderQueries.Count.ShouldBe(1);

        await documents.ExpandAsync(Token);

        documents.Children.Select(row => (row.Text, row.Kind)).ShouldBe([("Reports", FolderRowKind.Folder), ("Taxes", FolderRowKind.Folder)]);
        client.FolderQueries[1].ParentId.ShouldBe("docs");
    }

    [Fact]
    public async Task let_overlapping_refreshes_both_finish_without_cancelling_each_other()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new FakeIpcClient([], available: true) { HoldQuery = gate, FoldersReply = _ => Folders(("a", "Alpha")) };
        var tree = TreeOf(() => client);

        var first = tree.RefreshCommand.ExecuteAsync(null);
        var second = tree.RefreshCommand.ExecuteAsync(null);
        gate.SetResult();
        await Task.WhenAll(first, second).WaitAsync(Token);

        tree.Roots.Select(row => row.Text).ShouldBe(["Alpha"]);
    }

    [Fact]
    public async Task list_the_top_of_the_drive_first()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = query => Folders(("a", "Alpha")) };
        var tree = TreeOf(() => client);

        await tree.RefreshAsync(Token);

        client.FolderQueries.ShouldHaveSingleItem().ParentId.ShouldBeNull();
        tree.Roots.Select(row => row.Text).ShouldBe(["Alpha"]);
    }

    [Fact]
    public async Task show_an_error_row_when_listing_fails()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = query => query.ParentId is null ? Folders(("docs", "Documents")) : new Fail<RemoteFoldersView, IpcError>(new HandlerFailed("The provider could not be reached.")) };
        var tree = TreeOf(() => client);
        await tree.RefreshAsync(Token);

        await tree.Roots[0].ExpandAsync(Token);

        var row = tree.Roots[0].Children.ShouldHaveSingleItem();
        row.Kind.ShouldBe(FolderRowKind.Error);
        row.Text.ShouldBe("The provider could not be reached.");
    }

    [Fact]
    public async Task show_an_error_row_at_the_top_when_the_daemon_is_not_running()
    {
        var tree = TreeOf(() => new FakeIpcClient([], available: false));

        await tree.RefreshAsync(Token);

        var row = tree.Roots.ShouldHaveSingleItem();
        row.Kind.ShouldBe(FolderRowKind.Error);
        row.Text.ShouldContain("daemon");
    }

    [Fact]
    public async Task list_a_node_again_after_a_failure_when_it_expands_again()
    {
        var calls = 0;
        var client = new FakeIpcClient([], available: true) { FoldersReply = query => query.ParentId is null ? Folders(("docs", "Documents")) : ++calls == 1 ? new Fail<RemoteFoldersView, IpcError>(new HandlerFailed("Try later.")) : Folders(("sub", "Sub")) };
        var tree = TreeOf(() => client);
        await tree.RefreshAsync(Token);
        await tree.Roots[0].ExpandAsync(Token);

        await tree.Roots[0].ExpandAsync(Token);

        tree.Roots[0].Children.ShouldHaveSingleItem().Kind.ShouldBe(FolderRowKind.Folder);
    }

    [Fact]
    public async Task not_list_a_node_twice_once_it_has_loaded()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = query => query.ParentId is null ? Folders(("root-x", "RootX")) : Folders(("x", "X")) };
        var tree = TreeOf(() => client);
        await tree.RefreshAsync(Token);

        await tree.Roots[0].ExpandAsync(Token);
        await tree.Roots[0].ExpandAsync(Token);

        client.FolderQueries.Count.ShouldBe(2);
    }

    [Fact]
    public async Task load_when_the_view_sets_is_expanded()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = query => query.ParentId is null ? Folders(("root-x", "RootX")) : Folders(("x", "X")) };
        var tree = TreeOf(() => client);
        await tree.RefreshAsync(Token);

        tree.Roots[0].IsExpanded = true;
        await tree.Roots[0].ExpandCommand.ExecuteAsync(null);

        client.FolderQueries.Count.ShouldBe(2);
        tree.Roots[0].Children.ShouldHaveSingleItem().Kind.ShouldBe(FolderRowKind.Folder);
    }

    [Fact]
    public async Task honour_cancellation()
    {
        var tree = TreeOf(() => new FakeIpcClient([], available: true));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => tree.RefreshAsync(cancelled.Token));
    }

    [Fact]
    public async Task tick_a_folder_into_the_selection()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = _ => Folders(("docs", "Documents")) };
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null)) { AccountId = FakeIpcClient.KnownAccount };
        var tree = new FolderTreeViewModel(() => client, selection);
        await tree.RefreshAsync(Token);

        tree.Roots[0].IsSelected = true;

        selection.SelectedFolderIds.ShouldBe(["docs"]);
        tree.Roots[0].IsSelected.ShouldBe(true);
    }

    [Fact]
    public async Task show_a_stored_selection_as_ticked()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = _ => Folders(("docs", "Documents"), ("notes", "Notes")) };
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null)) { AccountId = FakeIpcClient.KnownAccount };
        selection.Select("notes", true);
        var tree = new FolderTreeViewModel(() => client, selection);

        await tree.RefreshAsync(Token);

        tree.Roots.Select(row => row.IsSelected).ShouldBe([false, true]);
    }

    [Fact]
    public async Task show_a_parent_as_partially_selected_when_a_descendant_is_selected()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = query => query.ParentId is null ? Folders(("docs", "Documents")) : Folders(("reports", "Reports"), ("taxes", "Taxes")) };
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null)) { AccountId = FakeIpcClient.KnownAccount };
        var tree = new FolderTreeViewModel(() => client, selection);
        await tree.RefreshAsync(Token);

        await tree.Roots[0].ExpandAsync(Token);

        var parentStateChanged = false;
        tree.Roots[0].PropertyChanged += (_, args) => parentStateChanged |= args.PropertyName == nameof(FolderNodeViewModel.IsSelected);
        tree.Roots[0].Children[0].IsSelected = true;

        tree.Roots[0].IsSelected.ShouldBeNull();
        tree.Roots[0].Children[0].IsSelected.ShouldBe(true);
        tree.Roots[0].Children[1].IsSelected.ShouldBe(false);
        parentStateChanged.ShouldBeTrue();
    }

    [Fact]
    public async Task show_descendants_as_selected_when_their_parent_is_selected()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = query => query.ParentId is null ? Folders(("photos", "Photos")) : Folders(("wallpapers", "Wallpapers"), ("albums", "Albums")) };
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null)) { AccountId = FakeIpcClient.KnownAccount };
        selection.SetFolderSelection("photos", "Photos", string.Empty, true);
        var tree = new FolderTreeViewModel(() => client, selection);
        await tree.RefreshAsync(Token);

        await tree.Roots[0].ExpandAsync(Token);

        tree.Roots[0].Children.Select(row => row.IsSelected).ShouldBe([true, true]);
        tree.Roots[0].Children.Select(row => row.CanChangeSelection).ShouldBe([true, true]);
    }

    [Fact]
    public async Task show_a_collapsed_parent_as_partially_selected_from_saved_scope_paths()
    {
        var storedJob = new SyncJobView(Guid.NewGuid(), FakeIpcClient.KnownAccount, "OneDrive", "/home/ada/OneDrive", SyncBootstrapMode.Merge);
        var client = new FakeIpcClient([], available: true)
        {
            JobsReply = new Ok<SyncJobsView, IpcError>(new SyncJobsView([storedJob])),
            ScopesReply = _ => new Ok<SyncScopesView, IpcError>(new SyncScopesView([new SyncScopeView("reports") { Path = "Documents/Reports" }], [])),
            FoldersReply = _ => Folders(("documents", "Documents"), ("notes", "Notes"))
        };
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null)) { AccountId = FakeIpcClient.KnownAccount };
        await selection.RefreshAsync(Token);
        var tree = new FolderTreeViewModel(() => client, selection);

        await tree.RefreshAsync(Token);

        tree.Roots.Select(row => row.IsSelected).ShouldBe([null, false]);
    }

    [Fact]
    public async Task let_a_child_be_excluded_from_an_inherited_selection()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = query => query.ParentId is null ? Folders(("photos", "Photos")) : Folders(("wallpapers", "Wallpapers"), ("albums", "Albums")) };
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null)) { AccountId = FakeIpcClient.KnownAccount };
        var tree = new FolderTreeViewModel(() => client, selection);
        await tree.RefreshAsync(Token);
        tree.Roots[0].IsSelected = true;
        await tree.Roots[0].ExpandAsync(Token);

        tree.Roots[0].Children[0].IsSelected = false;

        selection.Scopes.ShouldContain(scope => scope.RemoteRootId == "wallpapers" && scope.IsExcluded);
        tree.Roots[0].IsSelected.ShouldBeNull();
        tree.Roots[0].Children.Select(row => row.IsSelected).ShouldBe([false, true]);
    }

    [Fact]
    public async Task select_a_single_file_of_a_folder_that_is_not_ticked()
    {
        var client = new FakeIpcClient([], available: true)
        {
            FoldersReply = query => query.ParentId is null
                ? Folders(("docs", "Documents"))
                : new Ok<RemoteFoldersView, IpcError>(new RemoteFoldersView(2, [new RemoteFolderView("sub", "Sub"), new RemoteFolderView("a", "a.txt") { IsFile = true }]))
        };
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null)) { AccountId = FakeIpcClient.KnownAccount };
        var tree = new FolderTreeViewModel(() => client, selection);
        await tree.RefreshAsync(Token);
        await tree.Roots[0].ExpandAsync(Token);
        var file = tree.Roots[0].Children[1];

        file.IsSelected = true;

        client.FolderQueries.ShouldAllBe(query => query.IncludeFiles);
        file.Kind.ShouldBe(FolderRowKind.File);
        file.CanSelect.ShouldBeTrue();
        file.Children.ShouldBeEmpty();
        file.IsSelected.ShouldBe(true);
        tree.Roots[0].IsSelected.ShouldBeNull();
        tree.Roots[0].Children[0].IsSelected.ShouldBe(false);
        selection.Scopes.ShouldHaveSingleItem().Path.ShouldBe("Documents/a.txt");
    }

    [Fact]
    public async Task count_the_files_already_listed_when_loading_more()
    {
        var client = new FakeIpcClient([], available: true)
        {
            FoldersReply = query => new Ok<RemoteFoldersView, IpcError>(new RemoteFoldersView(3, query.Skip == 0
                ? [new RemoteFolderView("d", "Docs"), new RemoteFolderView("a", "a.txt") { IsFile = true }]
                : [new RemoteFolderView("b", "b.txt") { IsFile = true }]))
        };
        var tree = TreeOf(() => client);
        await tree.RefreshAsync(Token);

        await tree.Roots[2].LoadMoreAsync(Token);

        client.FolderQueries[1].Skip.ShouldBe(2);
        tree.Roots.Select(row => row.Text).ShouldBe(["Docs", "a.txt", "b.txt"]);
    }

    private static Ok<RemoteFoldersView, IpcError> Folders(params (string Id, string Name)[] folders)
        => new(new RemoteFoldersView(folders.Length, [.. folders.Select(folder => new RemoteFolderView(folder.Id, folder.Name))]));

    [Fact]
    public async Task end_a_level_with_a_more_row_that_lists_the_next_page_in_its_place()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = query => query.Skip == 0 ? Page(3, ("a", "Alpha"), ("b", "Beta")) : Page(3, ("c", "Gamma")) };
        var tree = TreeOf(() => client);
        await tree.RefreshAsync(Token);
        tree.Roots.Select(row => row.Kind).ShouldBe([FolderRowKind.Folder, FolderRowKind.Folder, FolderRowKind.More]);
        tree.Roots[2].IsMore.ShouldBeTrue();
        tree.Roots[2].CanSelect.ShouldBeFalse();

        await tree.Roots[2].LoadMoreAsync(Token);

        client.FolderQueries[1].Skip.ShouldBe(2);
        client.FolderQueries[1].ParentId.ShouldBeNull();
        tree.Roots.Select(row => row.Text).ShouldBe(["Alpha", "Beta", "Gamma"]);
    }

    [Fact]
    public async Task keep_the_more_row_below_an_error_when_the_next_page_fails()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = query => query.Skip == 0 ? Page(3, ("a", "Alpha")) : new Fail<RemoteFoldersView, IpcError>(new HandlerFailed("drive offline")) };
        var tree = TreeOf(() => client);
        await tree.RefreshAsync(Token);

        await tree.Roots[1].LoadMoreAsync(Token);

        tree.Roots.Select(row => (row.Kind, row.Text)).ShouldBe([(FolderRowKind.Folder, "Alpha"), (FolderRowKind.Error, "drive offline"), (FolderRowKind.More, PresentationConstants.MoreFoldersText)]);
    }

    [Fact]
    public async Task honour_cancellation_when_loading_more()
    {
        var client = new FakeIpcClient([], available: true) { FoldersReply = _ => Page(3, ("a", "Alpha")) };
        var tree = TreeOf(() => client);
        await tree.RefreshAsync(Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => tree.Roots[1].LoadMoreAsync(cancelled.Token));
    }

    private static Ok<RemoteFoldersView, IpcError> Page(int total, params (string Id, string Name)[] folders)
        => new(new RemoteFoldersView(total, [.. folders.Select(folder => new RemoteFolderView(folder.Id, folder.Name))]));
}
