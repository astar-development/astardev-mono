using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoManager.TestsUnit.Daemon;

/// <summary>Stands in for the CloudSync Daemon's IPC client: answers from memory and never opens a socket.</summary>
internal sealed class FakeDaemon : IIpcClient
{
    /// <summary>When false, connecting fails as it does when the Daemon is stopped.</summary>
    public bool Reachable { get; set; } = true;

    /// <summary>The state <see cref="GetDaemonStatus"/> reports.</summary>
    public DaemonState State { get; set; } = DaemonState.Running;

    /// <summary>How many times the client was disposed.</summary>
    public int Disposals { get; private set; }

    /// <summary>Each account's storage figures, which <see cref="GetProviders"/> returns.</summary>
    public List<ProviderInsightsView> Insights { get; } = [];

    /// <summary>Makes <see cref="GetProviders"/> fail with this reason.</summary>
    public string? ProvidersFailure { get; set; }

    /// <summary>The accounts <see cref="GetAccounts"/> lists.</summary>
    public List<AccountView> Accounts { get; } = [];

    /// <summary>The sync jobs <see cref="GetSyncJobs"/> lists, with the folders <see cref="GetSyncScopes"/> lists for each.</summary>
    public List<(SyncJobView Job, SyncScopeView[] Scopes)> Jobs { get; } = [];

    /// <summary>When set, <see cref="GetSyncJobs"/> is never answered.</summary>
    public bool JobsHang { get; set; }

    /// <summary>When set, <see cref="GetSyncScopes"/> fails with this message.</summary>
    public string? ScopesFailure { get; set; }

    /// <summary>What <see cref="GetFileStatistics"/> answers.</summary>
    public FileStatisticsView Statistics { get; set; } = new(0, 0, new NewFilesView(0, 0, 0), [], [], [], [], 0);

    /// <summary>When set, <see cref="GetFileStatistics"/> fails with this message.</summary>
    public string? StatisticsFailure { get; set; }

    /// <summary>Every statistics query asked, oldest first.</summary>
    public List<GetFileStatistics> StatisticsAsked { get; } = [];

    /// <summary>What <see cref="GetSearchCategories"/> answers.</summary>
    public SearchCategoriesView SearchCategories { get; set; } = new([]);

    /// <summary>The files <see cref="SearchFiles"/> pages through, in order; the filters are only recorded.</summary>
    public List<FileSearchResultView> SearchResults { get; } = [];

    /// <summary>When set, <see cref="SearchFiles"/> fails with this message.</summary>
    public string? SearchFailure { get; set; }

    /// <summary>Every search asked, oldest first.</summary>
    public List<SearchFiles> SearchAsked { get; } = [];

    /// <summary>The classification terms <see cref="GetClassificationTerms"/> pages through: category name, text and whether the user ignored it.</summary>
    public List<(string Category, string Text, bool Ignored)> Terms { get; } = [];

    /// <summary>Every classification terms page asked, oldest first.</summary>
    public List<GetClassificationTerms> TermsAsked { get; } = [];

    /// <summary>The image files <see cref="ListImageFiles"/> pages through.</summary>
    public FakeImageLibrary Images { get; } = new();

    /// <summary>Every tagging and untagging command sent, oldest first.</summary>
    public List<ICommand> Sent { get; } = [];

    /// <summary>The paths a tagging or untagging reports as not yet known; every other path is tagged or untagged.</summary>
    public HashSet<string> NotYetKnown { get; } = [];

    /// <summary>When set, tagging and untagging commands are answered with this outcome instead of being accepted.</summary>
    public CommandOutcome? CommandOutcome { get; set; }

    private readonly Dictionary<Guid, FileTaggingView> taggings = [];

    public Task Disconnected => Task.CompletedTask;

    public Task<Result<Unit, IpcError>> ConnectAsync(CancellationToken cancellationToken)
        => Task.FromResult<Result<Unit, IpcError>>(Reachable ? new Ok<Unit, IpcError>(Unit.Instance) : new Fail<Unit, IpcError>(new ConnectionFailed("No socket.")));

    public Task<Result<CommandResult, IpcError>> SendAsync(ICommand command, CancellationToken cancellationToken)
    {
        var (id, files, done) = command switch
        {
            TagFilesByPath tag => (tag.TaggingId, tag.Files, PathTaggingOutcome.Tagged),
            UntagFilesByPath untag => (untag.TaggingId, untag.Files, PathTaggingOutcome.Untagged),
            _ => throw new NotSupportedException(command.GetType().Name)
        };
        Sent.Add(command);
        if (CommandOutcome is { } refused) return Task.FromResult<Result<CommandResult, IpcError>>(new Ok<CommandResult, IpcError>(new CommandResult(refused, "Refused.")));

        taggings[id] = new FileTaggingView([.. files.Select(file => new PathTaggingView(file.Path, NotYetKnown.Contains(file.Path) ? PathTaggingOutcome.NotYetKnown : done))]);

        return Task.FromResult<Result<CommandResult, IpcError>>(new Ok<CommandResult, IpcError>(new CommandResult(AStarDev.CloudSync.IPC.CommandOutcome.Accepted)));
    }

    public Task<Result<TResult, IpcError>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken)
    {
        if (query is GetSyncJobs && JobsHang) return Task.Delay(Timeout.Infinite, cancellationToken).ContinueWith<Result<TResult, IpcError>>(_ => throw new OperationCanceledException(cancellationToken), TaskScheduler.Default);

        if (query is GetSyncScopes && ScopesFailure is { } unscoped) return Task.FromResult<Result<TResult, IpcError>>(new Fail<TResult, IpcError>(new HandlerFailed(unscoped)));

        if (query is GetFileStatistics statistics)
        {
            StatisticsAsked.Add(statistics);
            if (StatisticsFailure is { } failure) return Task.FromResult<Result<TResult, IpcError>>(new Fail<TResult, IpcError>(new HandlerFailed(failure)));
        }

        if (query is SearchFiles search)
        {
            SearchAsked.Add(search);
            if (SearchFailure is { } failed) return Task.FromResult<Result<TResult, IpcError>>(new Fail<TResult, IpcError>(new HandlerFailed(failed)));

            return Task.FromResult<Result<TResult, IpcError>>(new Ok<TResult, IpcError>((TResult)(object)new FileSearchView(SearchResults.Count, [.. SearchResults.Skip(search.Skip).Take(search.Take)])));
        }

        if (query is GetClassificationTerms terms)
        {
            TermsAsked.Add(terms);
            var categories = Terms.Select(term => term.Category).Distinct().Select(name => new ClassificationCategoryView(NameId(name), name)).ToList();
            var page = Terms.Skip(terms.Skip).Take(terms.Take).Select(term => new ClassificationTermView(NameId(term.Category + "/" + term.Text), term.Text, NameId(term.Category), "seed", term.Ignored, 0)).ToList();

            return Task.FromResult<Result<TResult, IpcError>>(new Ok<TResult, IpcError>((TResult)(object)new ClassificationTermsView(categories, page, Terms.Count)));
        }

        if (query is GetFileTagging tagging) return Task.FromResult<Result<TResult, IpcError>>(new Ok<TResult, IpcError>((TResult)(object)taggings[tagging.TaggingId]));

        if (query is ListImageFiles listing) return Task.FromResult((Result<TResult, IpcError>)(object)Images.List(listing));

        if (query is GetProviders && ProvidersFailure is { } providersFailed) return Task.FromResult<Result<TResult, IpcError>>(new Fail<TResult, IpcError>(new HandlerFailed(providersFailed)));

        object answer = query switch
        {
            GetDaemonStatus => new DaemonStatusView(State, "test", DateTimeOffset.UnixEpoch),
            GetAccounts => new AccountsView([.. Accounts]),
            GetSyncJobs => new SyncJobsView([.. Jobs.Select(job => job.Job)]),
            GetSyncScopes scopes => new SyncScopesView(Jobs.Single(job => job.Job.Id == scopes.SyncJobId).Scopes, []),
            GetFileStatistics => Statistics,
            GetSearchCategories => SearchCategories,
            GetProviders => new ProvidersView([], [.. Insights]),
            _ => throw new NotSupportedException(query.GetType().Name)
        };

        return Task.FromResult<Result<TResult, IpcError>>(new Ok<TResult, IpcError>((TResult)answer));
    }

    public void OnEvent<TEvent>(Action<TEvent> handler) where TEvent : IEvent { }

    public Task<Result<Unit, IpcError>> SubscribeAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync()
    {
        Disposals++;

        return ValueTask.CompletedTask;
    }

    private static Guid NameId(string name) => new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(name)));
}
