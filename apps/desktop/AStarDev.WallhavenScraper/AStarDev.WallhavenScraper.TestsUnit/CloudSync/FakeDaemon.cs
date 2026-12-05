using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.WallhavenScraper.TestsUnit.CloudSync;

/// <summary>Stands in for the CloudSync Daemon's IPC client: answers from memory and records every <see cref="TagFilesByPath"/>. Never opens a socket.</summary>
internal sealed class FakeDaemon : IIpcClient
{
    /// <summary>When false, connecting fails as it does when the Daemon is stopped.</summary>
    public bool Reachable { get; set; } = true;

    /// <summary>Paths the Daemon has recorded inside a sync scope; they are tagged.</summary>
    public HashSet<string> Recorded { get; } = [];

    /// <summary>Paths outside every sync scope.</summary>
    public HashSet<string> Outside { get; } = [];

    public List<TagFilesByPath> Sent { get; } = [];

    public List<SyncJobView> Jobs { get; } = [];

    public Dictionary<Guid, List<SyncScopeView>> Scopes { get; } = [];

    public Task Disconnected => Task.CompletedTask;

    public Task<Result<Unit, IpcError>> ConnectAsync(CancellationToken cancellationToken)
        => Task.FromResult<Result<Unit, IpcError>>(Reachable ? new Ok<Unit, IpcError>(Unit.Instance) : new Fail<Unit, IpcError>(new ConnectionFailed("No socket.")));

    public Task<Result<CommandResult, IpcError>> SendAsync(ICommand command, CancellationToken cancellationToken)
    {
        if (command is TagFilesByPath tagging) Sent.Add(tagging);

        return Task.FromResult<Result<CommandResult, IpcError>>(new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Accepted)));
    }

    public Task<Result<TResult, IpcError>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken)
    {
        object answer = query switch
        {
            GetDaemonStatus => new DaemonStatusView(DaemonState.Running, "test", DateTimeOffset.UnixEpoch),
            GetFileTagging tagging => new FileTaggingView([.. Sent.Single(sent => sent.TaggingId == tagging.TaggingId).Files.Select(file => new PathTaggingView(file.Path, Outcome(file.Path)))]),
            GetSyncJobs => new SyncJobsView(Jobs),
            GetSyncScopes scopes => new SyncScopesView(Scopes.GetValueOrDefault(scopes.SyncJobId) ?? [], []),
            _ => throw new NotSupportedException(query.GetType().Name)
        };

        return Task.FromResult<Result<TResult, IpcError>>(new Ok<TResult, IpcError>((TResult)answer));
    }

    public void OnEvent<TEvent>(Action<TEvent> handler) where TEvent : IEvent { }

    public Task<Result<Unit, IpcError>> SubscribeAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PathTaggingOutcome Outcome(string path)
        => Outside.Contains(path) ? PathTaggingOutcome.OutsideScope : Recorded.Contains(path) ? PathTaggingOutcome.Tagged : PathTaggingOutcome.NotYetKnown;
}
