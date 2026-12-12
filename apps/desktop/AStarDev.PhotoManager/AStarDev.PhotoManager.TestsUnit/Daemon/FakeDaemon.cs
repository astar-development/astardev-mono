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

    /// <summary>The accounts <see cref="GetAccounts"/> lists.</summary>
    public List<AccountView> Accounts { get; } = [];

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

    /// <summary>The image files <see cref="ListImageFiles"/> pages through.</summary>
    public FakeImageLibrary Images { get; } = new();

    public Task Disconnected => Task.CompletedTask;

    public Task<Result<Unit, IpcError>> ConnectAsync(CancellationToken cancellationToken)
        => Task.FromResult<Result<Unit, IpcError>>(Reachable ? new Ok<Unit, IpcError>(Unit.Instance) : new Fail<Unit, IpcError>(new ConnectionFailed("No socket.")));

    public Task<Result<CommandResult, IpcError>> SendAsync(ICommand command, CancellationToken cancellationToken) => throw new NotSupportedException(command.GetType().Name);

    public Task<Result<TResult, IpcError>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken)
    {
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

        if (query is ListImageFiles listing) return Task.FromResult((Result<TResult, IpcError>)(object)Images.List(listing));

        object answer = query switch
        {
            GetDaemonStatus => new DaemonStatusView(State, "test", DateTimeOffset.UnixEpoch),
            GetAccounts => new AccountsView([.. Accounts]),
            GetFileStatistics => Statistics,
            GetSearchCategories => SearchCategories,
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
}
