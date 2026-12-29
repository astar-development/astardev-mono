using System.Collections.ObjectModel;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Application;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.Presentation.SyncScopes;

/// <summary>The remote folder tree: the folders and files at the top of the drive, each folder listing what it holds only when it is first expanded.</summary>
public sealed partial class FolderTreeViewModel : ViewModelBase
{
    private readonly Func<IIpcClient> createClient;
    private readonly ScopeSelectionViewModel? selection;
    private int refreshes;

    /// <summary>Creates a tree that loads folders on demand and shows the current selection state.</summary>
    /// <param name="createClient">Creates a fresh client per request; one client is one connection.</param>
    /// <param name="selection">Holds which folders are ticked and which account's drive the tree shows. When <see langword="null"/>, or while it has no account, the tree shows a connect-first row and cannot be ticked.</param>
    public FolderTreeViewModel(Func<IIpcClient> createClient, ScopeSelectionViewModel? selection = null)
    {
        this.createClient = createClient;
        this.selection = selection;
        selection?.SelectionStateChanged += OnSelectionStateChanged;
    }

    internal ScopeSelectionViewModel? Selection => selection;

    /// <summary>The rows at the top of the drive: folders, or a single loading or error row. Replaced as a whole by every refresh.</summary>
    public ObservableCollection<FolderNodeViewModel> Roots { get; } = [];

    /// <summary>
    /// Lists the folders at the top of the drive. Failures show as an error row; cancellation surfaces as <see cref="OperationCanceledException"/>.
    /// Exposed to the view as <c>RefreshCommand</c>, which has no cancellation of its own, so overlapping refreshes never cancel each other.
    /// </summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var generation = Interlocked.Increment(ref refreshes);
        Roots.Clear();
        Roots.Add(FolderNodeViewModel.Loading());
        var rows = await ListAsync(Option.None<string>(), 0, Roots, null, cancellationToken);
        if (generation != Volatile.Read(ref refreshes)) return;

        Roots.Clear();
        foreach (var row in rows) Roots.Add(row);
        RefreshSelectionStates();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task Refresh() => RefreshAsync(CancellationToken.None);

    internal async Task<IReadOnlyList<FolderNodeViewModel>> ListAsync(Option<string> parentId, int skip, ObservableCollection<FolderNodeViewModel> level, FolderNodeViewModel? parent, CancellationToken cancellationToken)
    {
        if (selection?.AccountId is not { } accountId) return [FolderNodeViewModel.Failure(PresentationConstants.ConnectAccountFirstText)];

        await using var client = createClient();

        return await (await client.ConnectAsync(cancellationToken)).MatchAsync(_ => QueryAsync(client, accountId, new FolderPageRequest(parentId, skip, level, parent), cancellationToken), error => Task.FromResult(Failed(error)));
    }

    private async Task<IReadOnlyList<FolderNodeViewModel>> QueryAsync(IIpcClient client, Guid accountId, FolderPageRequest request, CancellationToken cancellationToken)
        => (await client.QueryAsync(new GetRemoteFolders(accountId, request.ParentId.ToNullable(), request.Skip, IncludeFiles: true), cancellationToken)).Match(page => Rows(page, request), Failed);

    private static IReadOnlyList<FolderNodeViewModel> Failed(IpcError error) => [FolderNodeViewModel.Failure(ConnectFailure.From(error).Message)];

    private IReadOnlyList<FolderNodeViewModel> Rows(RemoteFoldersView page, FolderPageRequest request)
    {
        var rows = page.Folders.Select(folder => new FolderNodeViewModel(folder.IsFile ? FolderRowKind.File : FolderRowKind.Folder, folder.Id, folder.Name, this, request.Parent)).ToList();

        return request.Skip + rows.Count < page.Total ? [.. rows, FolderNodeViewModel.More(request.ParentId.GetValueOrDefault(string.Empty), this, request.Level, request.Parent)] : rows;
    }

    internal void RefreshSelectionStates()
    {
        foreach (var root in Roots) root.RefreshSelectionState();
    }

    private void OnSelectionStateChanged(object? sender, EventArgs e) => RefreshSelectionStates();

    private sealed record FolderPageRequest(Option<string> ParentId, int Skip, ObservableCollection<FolderNodeViewModel> Level, FolderNodeViewModel? Parent);
}
