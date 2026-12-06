using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon;

/// <summary>
/// Looks at the queue every <see cref="ApplicationConstants.QueuePollInterval"/>, and whenever <see cref="PublishRequests"/> asks, and publishes <see cref="QueueChanged"/>, <see cref="SyncStatusChanged"/> and <see cref="DashboardChanged"/> when it moved, because operations start, finish and fail
/// on scheduler workers that know nothing of IPC.
/// The queue is counted once a look and all three answers are built from that count.
/// A failed publish is logged and dropped: a UI that misses one sees the next.
/// </summary>
internal sealed class QueuePublisher(QueueQuery queue, SyncStatusQuery status, DashboardSnapshotQuery dashboard, IOperationStore operations, IDatabaseWrites writes, PublishRequests requests, TimeProvider timeProvider, ILogger<QueuePublisher> logger) : BackgroundService
{
    /// <summary>Publishes the queue, the status bar values and the dashboard now when any differs from what was published last.</summary>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>.</param>
    public async Task PublishAsync(CancellationToken cancellationToken)
    {
        var counts = await QueueCounts.ReadAsync(operations, writes, cancellationToken);
        if (await queue.PublishIfChangedAsync(counts, cancellationToken) is Fail<Unit, IpcError> queueFail) DaemonLog.PublishFailed(logger, nameof(QueueChanged), queueFail.Error.Value, ErrorInfo.CodeOf(queueFail.Error.Value));
        if (await status.PublishIfChangedAsync(counts, cancellationToken) is Fail<Unit, IpcError> statusFail) DaemonLog.PublishFailed(logger, nameof(SyncStatusChanged), statusFail.Error.Value, ErrorInfo.CodeOf(statusFail.Error.Value));
        if (await dashboard.PublishIfChangedAsync(counts, cancellationToken) is Fail<Unit, IpcError> dashboardFail) DaemonLog.PublishFailed(logger, nameof(DashboardChanged), dashboardFail.Error.Value, ErrorInfo.CodeOf(dashboardFail.Error.Value));
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var polling = RequestEveryPollAsync(stoppingToken);
        await foreach (var _ in requests.ReadAllAsync(stoppingToken).ConfigureAwait(false)) await PublishAsync(stoppingToken);
        await polling.ConfigureAwait(false);
    }

    private async Task RequestEveryPollAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(ApplicationConstants.QueuePollInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false)) requests.Request();
    }
}
