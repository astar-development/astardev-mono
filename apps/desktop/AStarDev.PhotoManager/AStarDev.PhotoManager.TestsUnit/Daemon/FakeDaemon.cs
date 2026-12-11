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

    public Task Disconnected => Task.CompletedTask;

    public Task<Result<Unit, IpcError>> ConnectAsync(CancellationToken cancellationToken)
        => Task.FromResult<Result<Unit, IpcError>>(Reachable ? new Ok<Unit, IpcError>(Unit.Instance) : new Fail<Unit, IpcError>(new ConnectionFailed("No socket.")));

    public Task<Result<CommandResult, IpcError>> SendAsync(ICommand command, CancellationToken cancellationToken) => throw new NotSupportedException(command.GetType().Name);

    public Task<Result<TResult, IpcError>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken)
    {
        object answer = query switch
        {
            GetDaemonStatus => new DaemonStatusView(State, "test", DateTimeOffset.UnixEpoch),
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
