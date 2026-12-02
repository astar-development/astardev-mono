using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.TestsIntegration;

internal sealed class BlockingOperationExecutor : IOperationExecutor
{
    private readonly Lock gate = new();
    private TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Release()
    {
        lock (gate)
        {
            release.SetResult();
            release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public async Task<Result<Unit, ProviderError>> ExecuteAsync(Operation operation, CancellationToken cancellationToken)
    {
        Task waiting;
        lock (gate) waiting = release.Task;
        await waiting.WaitAsync(cancellationToken);

        return new Ok<Unit, ProviderError>(Unit.Instance);
    }
}
