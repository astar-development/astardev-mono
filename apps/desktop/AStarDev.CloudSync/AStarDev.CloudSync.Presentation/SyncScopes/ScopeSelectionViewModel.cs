using System.Collections.ObjectModel;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Application;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.Presentation.SyncScopes;

/// <summary>
/// Which remote folders are ticked, where they sync to locally and the sync job that records the choice. Before a job exists the ticks are only held here;
/// once it exists every tick or untick is sent to the daemon at once, so the selection survives a restart of either side.
/// </summary>
/// <param name="createClient">Creates a fresh client per request; one client is one connection.</param>
/// <param name="picker">Asks the user for a local folder when Browse is pressed.</param>
public sealed partial class ScopeSelectionViewModel(Func<IIpcClient> createClient, IFolderPicker picker) : ViewModelBase
{
    private Option<Guid> accountId = Option.None<Guid>();
    private string localRoot = string.Empty;
    private SyncBootstrapMode bootstrapMode = SyncBootstrapMode.Merge;
    private Option<SyncJobView> job = Option.None<SyncJobView>();
    private string? statusMessage;
    private bool isLoading;
    private bool isBusy;

    /// <summary>
    /// The account whose job and folders this selection shows. Setting a different account forgets the current job, ticks and local folder, so one account's choices never appear under another.
    /// <see langword="null"/> until an account is chosen; a read then adopts the account of the first stored job.
    /// </summary>
    public Guid? AccountId
    {
        get => accountId.ToNullable();
        set
        {
            if (accountId.ToNullable() == value) return;

            accountId = Option.FromNullable(value);
            ResetAccountSelection();
            NotifyAccountSelectionChanged();
        }
    }

    private void ResetAccountSelection()
    {
        job = Option.None<SyncJobView>();
        localRoot = string.Empty;
        bootstrapMode = SyncBootstrapMode.Merge;
        Scopes.Clear();
        SelectedFolderIds.Clear();
        UnsyncedFolders.Clear();
    }

    private void NotifyAccountSelectionChanged()
    {
        OnPropertyChanged(nameof(AccountId));
        OnPropertyChanged(nameof(LocalRoot));
        OnPropertyChanged(nameof(BootstrapMode));
        OnPropertyChanged(nameof(HasJob));
        OnPropertyChanged(nameof(JobSummary));
        OnPropertyChanged(nameof(HasUnsyncedFolders));
        OnPropertyChanged(nameof(CanCreateJob));
        SelectionStateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The selected and excluded folders with their paths, used to show inherited and partial selection.</summary>
    public ObservableCollection<SyncScopeView> Scopes { get; } = [];

    /// <summary>The ticked folders, as the provider's ids, in the order they were ticked or listed. Empty until the user ticks something or a stored job is loaded.</summary>
    public ObservableCollection<string> SelectedFolderIds { get; } = [];

    /// <summary>Names of the local top-level folders that no scope covers. They are not synced, so nothing in them is uploaded or deleted. Empty until a stored job is loaded.</summary>
    public ObservableCollection<string> UnsyncedFolders { get; } = [];

    /// <summary>True when <see cref="UnsyncedFolders"/> holds a folder, so the view shows its heading only then.</summary>
    public bool HasUnsyncedFolders => UnsyncedFolders.Count > 0;

    /// <summary>The bootstrap modes the user can pick from.</summary>
    public IReadOnlyList<SyncBootstrapMode> BootstrapModes { get; } = [SyncBootstrapMode.Download, SyncBootstrapMode.Upload, SyncBootstrapMode.Merge];

    /// <summary>True once the daemon holds a sync job for <see cref="AccountId"/>. An account has one, so the form is then read-only.</summary>
    public bool HasJob => job is Option<SyncJobView>.Some;

    /// <summary>The local folder the job syncs to, typed or picked. After a job exists it shows the job's folder.</summary>
    public string LocalRoot
    {
        get => localRoot;
        set
        {
            if (SetProperty(ref localRoot, value)) OnPropertyChanged(nameof(CanCreateJob));
        }
    }

    /// <summary>How the first synchronisation treats content on both sides. Defaults to <see cref="SyncBootstrapMode.Merge"/>, which discards nothing.</summary>
    public SyncBootstrapMode BootstrapMode
    {
        get => bootstrapMode;
        set => SetProperty(ref bootstrapMode, value);
    }

    /// <summary>One line describing the stored job, empty while there is none.</summary>
    public string JobSummary => job.Match(stored => string.Format(PresentationConstants.JobSummaryFormat, stored.LocalRootPath, stored.BootstrapMode), () => string.Empty);

    /// <summary>True when no job exists yet, a local folder is given, at least one folder is ticked and no request is running.</summary>
    public bool CanCreateJob => !HasJob && !isBusy && !string.IsNullOrWhiteSpace(localRoot) && SelectedFolderIds.Count > 0;

    /// <summary>Why the last request failed, worded for the user. <see langword="null"/> after a request that worked.</summary>
    public string? StatusMessage
    {
        get => statusMessage;
        private set => SetProperty(ref statusMessage, value);
    }

    /// <summary>True while the stored job and selection are being read. Goes back to <see langword="false"/> when the read has finished or failed.</summary>
    public bool IsLoading
    {
        get => isLoading;
        private set => SetProperty(ref isLoading, value);
    }

    /// <summary>True while a job is being created. The daemon may take a moment to answer.</summary>
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value)) OnPropertyChanged(nameof(CanCreateJob));
        }
    }

    /// <summary>Tells whether a folder is ticked.</summary>
    /// <param name="folderId">The provider's id of the folder.</param>
    /// <returns><see langword="true"/> when the folder is in <see cref="SelectedFolderIds"/>.</returns>
    public bool IsSelected(string folderId) => SelectedFolderIds.Contains(folderId);

    /// <summary>Tells whether the most specific stored scope covering a path includes it.</summary>
    /// <param name="path">A folder path from the drive root.</param>
    /// <returns>True when the most specific matching scope includes the path.</returns>
    public bool IsSelectedPath(string path)
        => Scopes
            .Where(scope => scope.RemoteRootId == "root" || Contains(scope.Path, path))
            .OrderByDescending(scope => scope.Path.Length)
            .ThenByDescending(scope => scope.IsExcluded)
            .FirstOrDefault() is { IsExcluded: false };

    /// <summary>Tells whether a more specific scope changes the effective selection below a path.</summary>
    /// <param name="path">A folder path from the drive root.</param>
    /// <returns>True when the path contains both selected and unselected content.</returns>
    internal bool HasPartialSelection(string path)
    {
        var selected = IsSelectedPath(path);
        return Scopes.Any(scope => IsStrictDescendant(path, scope.Path) && IsSelectedPath(scope.Path) != selected);
    }

    /// <summary>Ticks or unticks a folder. Does nothing when the folder is already in that state. When a job exists the change is also sent to the daemon.</summary>
    /// <param name="folderId">The provider's id of the folder.</param>
    /// <param name="selected"><see langword="true"/> to tick, <see langword="false"/> to untick.</param>
    public void Select(string folderId, bool selected)
    {
        if (selected == IsSelected(folderId)) return;

        ReplaceScope(folderId, selected ? new SyncScopeView(folderId) : null);
        if (HasJob) ApplyCommand.Execute(new ScopeChange(folderId, selected));
    }

    /// <summary>Changes one folder's effective selection, adding or removing an exclusion when an ancestor scope covers it.</summary>
    /// <param name="folderId">The provider's id for the folder.</param>
    /// <param name="path">The folder's drive-relative path.</param>
    /// <param name="parentPath">The folder's parent's drive-relative path, empty for a top-level folder.</param>
    /// <param name="selected">True to include the folder; false to exclude it.</param>
    public void SetFolderSelection(string folderId, string path, string parentPath, bool selected)
    {
        var current = IsSelected(folderId) || IsSelectedPath(path);
        if (current == selected) return;

        var next = selected
            ? IsSelectedPath(parentPath) ? null : new SyncScopeView(folderId) { Path = path }
            : IsSelectedPath(parentPath) ? new SyncScopeView(folderId) { Path = path, IsExcluded = true } : null;
        ReplaceScope(folderId, next, path);
        if (HasJob) ApplyCommand.Execute(new ScopeChange(folderId, selected) { Path = path });
    }

    /// <summary>Asks the user for a local folder and puts it in <see cref="LocalRoot"/>. A dismissed dialog leaves <see cref="LocalRoot"/> as it was. Also exposed to the view as <c>BrowseCommand</c>.</summary>
    /// <param name="cancellationToken">Cancelling abandons the dialog and surfaces as <see cref="OperationCanceledException"/>.</param>
    [RelayCommand]
    public async Task BrowseAsync(CancellationToken cancellationToken)
    {
        if (Option.FromNullable(await picker.PickFolderAsync(cancellationToken)) is Option<string>.Some chosen) LocalRoot = chosen.Value;
    }

    /// <summary>
    /// Reads the stored job and its folders. With a job, shows its folder and mode and replaces the ticks with the stored ones; without one, leaves the ticks as they are.
    /// Failures land in <see cref="StatusMessage"/>; cancellation surfaces as <see cref="OperationCanceledException"/>. Exposed to the view as <c>RefreshCommand</c>, which has no cancellation of its own, so overlapping refreshes never cancel each other.
    /// </summary>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        IsLoading = true;

        try
        {
            await using var client = createClient();

            switch (await ConnectAsync(client, cancellationToken).BindAsync(_ => LoadAsync(client, cancellationToken)))
            {
                case Ok<StoredSelection, ConnectFailure> ok:
                    Show(ok.Value);
                    break;
                case Fail<StoredSelection, ConnectFailure> fail:
                    StatusMessage = fail.Error.Message;
                    break;
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task Refresh() => RefreshAsync(CancellationToken.None);

    /// <summary>
    /// Creates the sync job for <see cref="AccountId"/> (the first account when none is chosen) with <see cref="LocalRoot"/> and <see cref="BootstrapMode"/>, then adds every ticked folder to it. The daemon checks the local folder.
    /// Failures land in <see cref="StatusMessage"/>; a failure while adding folders leaves the job in place. Cancellation surfaces as <see cref="OperationCanceledException"/>.
    /// Also exposed to the view as <c>CreateJobCommand</c>.
    /// </summary>
    /// <param name="cancellationToken">Cancelling abandons the wait; the daemon may still finish the request.</param>
    [RelayCommand]
    public async Task CreateJobAsync(CancellationToken cancellationToken)
    {
        if (!CanCreateJob) return;

        IsBusy = true;
        StatusMessage = null;

        try
        {
            await using var client = createClient();

            switch (await ConnectAsync(client, cancellationToken).BindAsync(_ => CreateAsync(client, cancellationToken)))
            {
                case Ok<CreatedJob, ConnectFailure> ok:
                    Show(new StoredSelection(Option.Some(ok.Value.Job), [.. Scopes], []));
                    StatusMessage = ok.Value.ScopeFailure.ToNullable();
                    break;
                case Fail<CreatedJob, ConnectFailure> fail:
                    StatusMessage = fail.Error.Message;
                    break;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Sends one tick or untick to the daemon. Does nothing while no job exists. A refusal lands in <see cref="StatusMessage"/> and the ticks are read back from the daemon, so they never show a state it does not hold.
    /// Calls may overlap, so quick successive ticks are all sent. Exposed to the view as <c>ApplyCommand</c>, which has no cancellation of its own, so overlapping ticks never cancel each other.
    /// </summary>
    /// <param name="change">The folder and whether it was ticked.</param>
    /// <param name="cancellationToken">Cancelling abandons the wait; the daemon may still finish the request.</param>
    public async Task ApplyAsync(ScopeChange change, CancellationToken cancellationToken)
    {
        if (job is not Option<SyncJobView>.Some current) return;

        await using var client = createClient();

        var sent = await ConnectAsync(client, cancellationToken).BindAsync(_ => change.Path.Length == 0
            ? SendScopeChangeAsync(client, current.Value, change, cancellationToken)
            : SendSelectionAsync(client, current.Value, change, cancellationToken));
        if (sent is Fail<Unit, ConnectFailure> failure)
        {
            await RefreshAsync(cancellationToken);
            StatusMessage = failure.Error.Message;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task Apply(ScopeChange change) => ApplyAsync(change, CancellationToken.None);

    /// <summary>
    /// Asks the daemon to create the remote folder for one of <see cref="UnsyncedFolders"/> in the drive of <see cref="AccountId"/> and sync it, then reads the selection back so the folder moves from the unsynced list to the ticks.
    /// Does nothing while no job exists. A refusal lands in <see cref="StatusMessage"/> and the lists stay as they were. Exposed to the view as <c>AddUnsyncedFolderCommand</c>, taking the folder name as its parameter.
    /// </summary>
    /// <param name="folderName">The name as listed in <see cref="UnsyncedFolders"/>.</param>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>; the daemon may still finish the request.</param>
    public async Task AddUnsyncedFolderAsync(string folderName, CancellationToken cancellationToken)
    {
        if (job is not Option<SyncJobView>.Some current) return;

        StatusMessage = null;
        await using var client = createClient();

        var sent = await ConnectAsync(client, cancellationToken).BindAsync(async Task<Result<Unit, ConnectFailure>> (_) => AnswerOf(await client.SendAsync(new AddLocalFolderScope(current.Value.Id, folderName), cancellationToken)));

        if (sent is Fail<Unit, ConnectFailure> failure) StatusMessage = failure.Error.Message;
        else await RefreshAsync(cancellationToken);
    }

    [RelayCommand]
    private Task AddUnsyncedFolder(string folderName) => AddUnsyncedFolderAsync(folderName, CancellationToken.None);

    private static async Task<Result<Unit, ConnectFailure>> ConnectAsync(IIpcClient client, CancellationToken cancellationToken)
        => await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From);

    private async Task<Result<StoredSelection, ConnectFailure>> LoadAsync(IIpcClient client, CancellationToken cancellationToken)
        => await client.QueryAsync(new GetSyncJobs(), cancellationToken)
            .MapErrorAsync(ConnectFailure.From)
            .BindAsync(jobs => JobOfAccount(jobs).Match(stored => LoadScopesAsync(client, stored, cancellationToken),
                () => Task.FromResult<Result<StoredSelection, ConnectFailure>>(new Ok<StoredSelection, ConnectFailure>(new StoredSelection(Option.None<SyncJobView>(), [], [])))));

    private static async Task<Result<StoredSelection, ConnectFailure>> LoadScopesAsync(IIpcClient client, SyncJobView stored, CancellationToken cancellationToken)
        => (await client.QueryAsync(new GetSyncScopes(stored.Id), cancellationToken).MapErrorAsync(ConnectFailure.From)).Map(scopes => new StoredSelection(Option.Some(stored), scopes.Scopes, scopes.UnsyncedFolders));

    private Option<SyncJobView> JobOfAccount(SyncJobsView view) => Option.FromNullable(accountId.Match(chosen => view.Jobs.FirstOrDefault(stored => stored.AccountId == chosen), () => view.Jobs.FirstOrDefault()));

    private Option<AccountView> AccountOf(AccountsView view) => Option.FromNullable(accountId.Match(chosen => view.Accounts.FirstOrDefault(account => account.Id == chosen), () => view.Accounts.FirstOrDefault()));

    private async Task<Result<CreatedJob, ConnectFailure>> CreateAsync(IIpcClient client, CancellationToken cancellationToken)
        => await client.QueryAsync(new GetAccounts(), cancellationToken)
            .MapErrorAsync(ConnectFailure.From)
            .BindAsync(accounts => AccountOf(accounts).Match(account => SendCreateAsync(client, account, cancellationToken),
                () => Task.FromResult<Result<CreatedJob, ConnectFailure>>(new Fail<CreatedJob, ConnectFailure>(new ConnectFailure(PresentationConstants.ConnectAccountFirstText)))));

    private async Task<Result<CreatedJob, ConnectFailure>> SendCreateAsync(IIpcClient client, AccountView account, CancellationToken cancellationToken)
        => await client.SendAsync(new CreateSyncJob(account.Id, localRoot.Trim(), bootstrapMode), cancellationToken)
            .MapErrorAsync(ConnectFailure.From)
            .BindAsync(sent => sent.Outcome == CommandOutcome.Accepted ? FindJobAsync(client, account, cancellationToken) : Task.FromResult(Result.Failure<CreatedJob, ConnectFailure>(new ConnectFailure(sent.Message ?? PresentationConstants.RequestRejectedText))));

    private async Task<Result<CreatedJob, ConnectFailure>> FindJobAsync(IIpcClient client, AccountView account, CancellationToken cancellationToken)
        => await client.QueryAsync(new GetSyncJobs(), cancellationToken)
            .MapErrorAsync(ConnectFailure.From)
            .BindAsync(jobs => Option.FromNullable(jobs.Jobs.FirstOrDefault(stored => stored.AccountId == account.Id)).Match(created => AddScopesAsync(client, created, cancellationToken),
                () => Task.FromResult<Result<CreatedJob, ConnectFailure>>(new Fail<CreatedJob, ConnectFailure>(new ConnectFailure(PresentationConstants.JobNotFoundText)))));

    private async Task<Result<CreatedJob, ConnectFailure>> AddScopesAsync(IIpcClient client, SyncJobView created, CancellationToken cancellationToken)
    {
        var sent = await SelectedFolderIds.ToList().FoldAsync(Unit.Instance, (_, folderId) => SendScopeChangeAsync(client, created, new ScopeChange(folderId, true), cancellationToken))
            .BindAsync(_ => Scopes.Where(scope => scope.IsExcluded).ToList().FoldAsync(Unit.Instance, (_, scope) => SendSelectionAsync(client, created, new ScopeChange(scope.RemoteRootId, false) { Path = scope.Path }, cancellationToken)));

        return new Ok<CreatedJob, ConnectFailure>(new CreatedJob(created, sent.Match(_ => Option.None<string>(), failure => Option.Some(failure.Message))));
    }

    private static async Task<Result<Unit, ConnectFailure>> SendScopeChangeAsync(IIpcClient client, SyncJobView target, ScopeChange change, CancellationToken cancellationToken)
        => AnswerOf(await client.SendAsync(change.Selected ? new AddSyncScope(target.Id, change.FolderId) : new RemoveSyncScope(target.Id, change.FolderId), cancellationToken));

    private static async Task<Result<Unit, ConnectFailure>> SendSelectionAsync(IIpcClient client, SyncJobView target, ScopeChange change, CancellationToken cancellationToken)
        => AnswerOf(await client.SendAsync(new SetSyncScopeSelection(target.Id, change.FolderId, change.Selected), cancellationToken));

    private static Result<Unit, ConnectFailure> AnswerOf(Result<CommandResult, IpcError> reply)
        => reply.MapError(ConnectFailure.From).Bind(sent => sent.Outcome == CommandOutcome.Accepted ? Result.Success<Unit, ConnectFailure>(Unit.Instance) : Result.Failure<Unit, ConnectFailure>(new ConnectFailure(sent.Message ?? PresentationConstants.RequestRejectedText)));

    private void Show(StoredSelection stored)
    {
        job = stored.Job;
        if (stored.Job is Option<SyncJobView>.Some found)
        {
            accountId = Option.Some(found.Value.AccountId);
            OnPropertyChanged(nameof(AccountId));
            LocalRoot = found.Value.LocalRootPath;
            BootstrapMode = found.Value.BootstrapMode;
            ReplaceScopes(stored.Scopes);
            UnsyncedFolders.Clear();
            foreach (var name in stored.UnsyncedFolders) UnsyncedFolders.Add(name);
            OnPropertyChanged(nameof(HasUnsyncedFolders));
            SelectionStateChanged?.Invoke(this, EventArgs.Empty);
        }

        OnPropertyChanged(nameof(HasJob));
        OnPropertyChanged(nameof(JobSummary));
        OnPropertyChanged(nameof(CanCreateJob));
    }

    internal event EventHandler? SelectionStateChanged;

    // Matched by path too: a file replaced in the drive has a new id at the same path.
    private void ReplaceScope(string folderId, SyncScopeView? next, string path = "")
    {
        foreach (var current in Scopes.Where(scope => scope.RemoteRootId == folderId || (path.Length > 0 && scope.Path == path)).ToList()) Scopes.Remove(current);
        if (next is not null) Scopes.Add(next);

        RefreshFolderIds();
    }

    private void ReplaceScopes(IReadOnlyList<SyncScopeView> scopes)
    {
        Scopes.Clear();
        foreach (var scope in scopes) Scopes.Add(scope);
        RefreshFolderIds();
    }

    private void RefreshFolderIds()
    {
        SelectedFolderIds.Clear();
        foreach (var scope in Scopes.Where(scope => !scope.IsExcluded)) SelectedFolderIds.Add(scope.RemoteRootId);
        OnPropertyChanged(nameof(CanCreateJob));
        SelectionStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private static bool Contains(string folder, string path)
        => !string.IsNullOrEmpty(folder) && (path == folder || path.StartsWith($"{folder}/", StringComparison.Ordinal));

    private static bool IsStrictDescendant(string folder, string path)
        => !string.IsNullOrEmpty(folder) && !string.IsNullOrEmpty(path) && path.StartsWith($"{folder}/", StringComparison.Ordinal);

    private sealed record StoredSelection(Option<SyncJobView> Job, IReadOnlyList<SyncScopeView> Scopes, IReadOnlyList<string> UnsyncedFolders);

    private sealed record CreatedJob(SyncJobView Job, Option<string> ScopeFailure);
}
