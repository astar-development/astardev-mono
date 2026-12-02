using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.TestsIntegration;

internal sealed class RecordingPlanStore : IPlanStore
{
    public List<PlanBatch> Batches { get; } = [];

    public Task<Result<IReadOnlyList<ConflictId>, StoreError>> SaveAsync(PlanBatch batch, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Batches.Add(batch);

        return Task.FromResult<Result<IReadOnlyList<ConflictId>, StoreError>>(new Ok<IReadOnlyList<ConflictId>, StoreError>([.. batch.Conflicts.Select(planned => planned.Conflict.Id)]));
    }
}
