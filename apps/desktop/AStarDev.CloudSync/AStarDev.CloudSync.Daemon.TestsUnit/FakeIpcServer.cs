using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon.TestsUnit;

internal sealed class FakeIpcServer(List<string> ran, IpcError? startFailure = null) : IIpcServer
{
    private readonly Dictionary<Type, Delegate> queries = [];
    private readonly Dictionary<Type, Delegate> commands = [];

    public bool Stopped { get; private set; }

    public List<IEvent> Published { get; } = [];

    public List<Type> Mapped { get; } = [];

    public bool Answers<TQuery>() => queries.ContainsKey(typeof(TQuery));

    public bool Handles<TCommand>() => commands.ContainsKey(typeof(TCommand));

    public Task<Result<TResult, IpcError>> QueryAsync<TQuery, TResult>(TQuery query, CancellationToken cancellationToken)
        where TQuery : IQuery<TResult>
        => queries.TryGetValue(typeof(TQuery), out var handler)
            ? ((Func<TQuery, CancellationToken, Task<Result<TResult, IpcError>>>)handler)(query, cancellationToken)
            : Task.FromResult<Result<TResult, IpcError>>(new Fail<TResult, IpcError>(new HandlerFailed($"No handler is mapped for '{typeof(TQuery).Name}'.")));

    public void MapCommand<TCommand>(Func<TCommand, CancellationToken, Task<Result<CommandResult, IpcError>>> handler)
        where TCommand : ICommand
    {
        Mapped.Add(typeof(TCommand));
        commands[typeof(TCommand)] = handler;
    }

    public void MapQuery<TQuery, TResult>(Func<TQuery, CancellationToken, Task<Result<TResult, IpcError>>> handler)
        where TQuery : IQuery<TResult>
    {
        Mapped.Add(typeof(TQuery));
        queries[typeof(TQuery)] = handler;
    }

    public Task<Result<Unit, IpcError>> StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ran.Add("ipc");

        return Task.FromResult<Result<Unit, IpcError>>(startFailure is { } failure ? new Fail<Unit, IpcError>(failure) : new Ok<Unit, IpcError>(Unit.Instance));
    }

    public Task<Result<Unit, IpcError>> PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        Published.Add(@event);

        return Task.FromResult<Result<Unit, IpcError>>(new Ok<Unit, IpcError>(Unit.Instance));
    }

    public Task<Result<Unit, IpcError>> StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Stopped = true;

        return Task.FromResult<Result<Unit, IpcError>>(new Ok<Unit, IpcError>(Unit.Instance));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
