using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Persistence;

/// <summary>Forgets removed items deleted more than <see cref="IImageFileStore.RemovedItemRetentionDays"/> days ago once an hour, so the table stays small. The first run is one interval after start, so startup never waits on it.</summary>
internal sealed class RemovedItemPruningService(ImageFileStore store, TimeProvider timeProvider, ILogger<RemovedItemPruningService> logger) : BackgroundService
{
    private static readonly TimeSpan interval = TimeSpan.FromHours(1);

    /// <summary>Prunes once.</summary>
    /// <param name="cancellationToken">Cancelling abandons the prune.</param>
    /// <returns>A task that completes when the prune finished or failed; failure is logged, never thrown.</returns>
    internal async Task PruneOnceAsync(CancellationToken cancellationToken)
    {
        const int days = IImageFileStore.RemovedItemRetentionDays;
        switch (await store.PruneRemovedAsync(timeProvider.GetUtcNow().AddDays(-days), cancellationToken).ConfigureAwait(false))
        {
            case Ok<int, StoreError> ok:
                PersistenceLog.RemovedItemsPruned(logger, ok.Value, days);
                break;
            case Fail<int, StoreError> failure:
                PersistenceLog.RemovedItemPruneFailed(logger, failure.Error.Value.ToString() ?? string.Empty, ErrorInfo.CodeOf(failure.Error.Value));
                break;
        }
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false)) await PruneOnceAsync(stoppingToken).ConfigureAwait(false);
    }
}
