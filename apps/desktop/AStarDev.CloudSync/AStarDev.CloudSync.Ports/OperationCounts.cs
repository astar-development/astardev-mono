using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Ports;

/// <summary>Sums the operation counts of <see cref="IOperationStore.CountByJobAndStatusAsync"/>, so one read answers both per-job and whole-queue questions.</summary>
public static class OperationCounts
{
    /// <summary>Adds up the jobs.</summary>
    /// <param name="byJob">Operations in each status for each job.</param>
    /// <returns>Operations in each status over every job; a status no job has is missing.</returns>
    public static IReadOnlyDictionary<OperationStatus, int> ByStatus(IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>> byJob)
        => byJob.Values.SelectMany(counts => counts).GroupBy(count => count.Key).ToDictionary(status => status.Key, status => status.Sum(count => count.Value));
}
