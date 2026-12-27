using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Copying;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Daemon;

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

    /// <summary>The terms and user tags the photo and file manager copies.</summary>
    public FakeClassifications? Classifications { get; init; }

    /// <summary>The image files <see cref="ListImageFiles"/> pages through.</summary>
    public FakeImageLibrary Images { get; } = new();

    public Task Disconnected => Task.CompletedTask;

    public Task<Result<Unit, IpcError>> ConnectAsync(CancellationToken cancellationToken)
        => Task.FromResult<Result<Unit, IpcError>>(Reachable ? new Ok<Unit, IpcError>(Unit.Instance) : new Fail<Unit, IpcError>(new ConnectionFailed("No socket.")));

    public Task<Result<CommandResult, IpcError>> SendAsync(ICommand command, CancellationToken cancellationToken) => throw new NotSupportedException(command.GetType().Name);

    public Task<Result<TResult, IpcError>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken)
    {
        if (query is GetSyncJobs && JobsHang) return Task.Delay(Timeout.Infinite, cancellationToken).ContinueWith<Result<TResult, IpcError>>(_ => throw new OperationCanceledException(cancellationToken), TaskScheduler.Default);

        if (query is GetSyncScopes && ScopesFailure is { } unscoped) return Task.FromResult<Result<TResult, IpcError>>(new Fail<TResult, IpcError>(new HandlerFailed(unscoped)));

        if (query is GetClassificationTerms or ListUserFileTags && Classifications is { } held) return Task.FromResult(held.Answer(query));

        if (query is ListImageFiles listing) return Task.FromResult((Result<TResult, IpcError>)(object)Images.List(listing));

        if (query is GetProviders && ProvidersFailure is { } providersFailed) return Task.FromResult<Result<TResult, IpcError>>(new Fail<TResult, IpcError>(new HandlerFailed(providersFailed)));

        object answer = query switch
        {
            GetDaemonStatus => new DaemonStatusView(State, "test", DateTimeOffset.UnixEpoch),
            GetAccounts => new AccountsView([.. Accounts]),
            GetSyncJobs => new SyncJobsView([.. Jobs.Select(job => job.Job)]),
            GetSyncScopes scopes => new SyncScopesView(Jobs.Single(job => job.Job.Id == scopes.SyncJobId).Scopes, []),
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

}
