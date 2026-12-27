using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Contracts;

namespace AStarDev.WallhavenScraper.TestsUnit.CloudSync;

/// <summary>Stands in for the photo and file manager's IPC client: answers from memory and records every <see cref="TagFiles"/>. Like the photo and file manager, it knows no other message.</summary>
internal sealed class FakePhotoManager : IIpcClient
{
    /// <summary>When false, connecting fails as it does when the photo and file manager is closed.</summary>
    public bool Reachable { get; set; } = true;

    /// <summary>Paths in the photo index; they are tagged.</summary>
    public HashSet<string> Indexed { get; } = [];

    /// <summary>Paths outside every synced folder.</summary>
    public HashSet<string> Outside { get; } = [];

    /// <summary>The answers to the first commands, in order; every later command is accepted.</summary>
    public Queue<CommandOutcome> Refusals { get; } = [];

    public List<TagFiles> Sent { get; } = [];

    /// <summary>How many times the client was disposed.</summary>
    public int Disposals { get; private set; }

    public Task Disconnected => Task.CompletedTask;

    public Task<Result<Unit, IpcError>> ConnectAsync(CancellationToken cancellationToken)
        => Task.FromResult<Result<Unit, IpcError>>(Reachable ? new Ok<Unit, IpcError>(Unit.Instance) : new Fail<Unit, IpcError>(new ConnectionFailed("No socket.")));

    public Task<Result<CommandResult, IpcError>> SendAsync(ICommand command, CancellationToken cancellationToken)
    {
        Sent.Add((TagFiles)command);

        return Task.FromResult<Result<CommandResult, IpcError>>(new Ok<CommandResult, IpcError>(new CommandResult(Refusals.TryDequeue(out var refusal) ? refusal : CommandOutcome.Accepted)));
    }

    public Task<Result<TResult, IpcError>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken)
    {
        object answer = query switch
        {
            GetTaggingResult tagging => new TaggingResult([.. Sent.Single(sent => sent.RequestId == tagging.RequestId).Files.Select(file => new TaggedPath(file.Path, Outcome(file.Path)))]),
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

    private TaggingOutcome Outcome(string path)
        => Outside.Contains(path) ? TaggingOutcome.Outside : Indexed.Contains(path) ? TaggingOutcome.Tagged : TaggingOutcome.NotYetKnown;
}
