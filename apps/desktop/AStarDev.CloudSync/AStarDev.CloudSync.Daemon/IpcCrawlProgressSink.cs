using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Records crawl progress in the <see cref="ActivityTracker"/> and tells every subscribed UI with <see cref="CrawlProgressChanged"/> and <see cref="ActivityChanged"/> events. The report that finishes a folder also names its account and folder path, read from the job and scope stores.</summary>
internal sealed class IpcCrawlProgressSink(IIpcServer server, ActivityTracker tracker, ISyncJobStore jobs, ISyncScopeStore scopes, SyncStatusQuery status, DashboardSnapshotQuery dashboard, QueueQuery queue, ILogger<IpcCrawlProgressSink> logger) : ICrawlProgressSink
{
    /// <inheritdoc/>
    /// <remarks>A failed publish is logged and dropped: a UI that misses one report sees the next.</remarks>
    public async Task ReportAsync(CrawlProgress progress, CancellationToken cancellationToken)
    {
        var activity = await tracker.ApplyAsync(progress, cancellationToken);
        var (accountId, folderPath) = progress.Completed ? await FinishedFolderAsync(progress, cancellationToken) : (Option.None<Guid>(), Option.None<string>());
        await PublishAsync(new CrawlProgressChanged(progress.SyncJobId.Value, progress.RemoteRootId.Value, progress.ItemsIndexed, progress.Completed, progress.Delta ? CrawlPhase.Syncing : CrawlPhase.Crawling, progress.ItemsTotal, accountId is Option<Guid>.Some account ? account.Value : null, folderPath is Option<string>.Some folder ? folder.Value : null), cancellationToken);
        await PublishAsync(new ActivityChanged(activity), cancellationToken);
        if (await status.PublishIfChangedAsync(cancellationToken) is Fail<Unit, IpcError> fail) DaemonLog.PublishFailed(logger, nameof(SyncStatusChanged), fail.Error.Value, ErrorInfo.CodeOf(fail.Error.Value));
        if (await dashboard.PublishIfChangedAsync(cancellationToken) is Fail<Unit, IpcError> dashboardFail) DaemonLog.PublishFailed(logger, nameof(DashboardChanged), dashboardFail.Error.Value, ErrorInfo.CodeOf(dashboardFail.Error.Value));
        if (await queue.PublishIfChangedAsync(cancellationToken) is Fail<Unit, IpcError> queueFail) DaemonLog.PublishFailed(logger, nameof(QueueChanged), queueFail.Error.Value, ErrorInfo.CodeOf(queueFail.Error.Value));
    }

    private async Task<(Option<Guid> AccountId, Option<string> FolderPath)> FinishedFolderAsync(CrawlProgress progress, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(progress.SyncJobId, cancellationToken);
        var listed = await scopes.ListAsync(progress.SyncJobId, cancellationToken);
        var accountId = job is Ok<SyncJob, StoreError> found ? Option.Some(found.Value.AccountId.Value) : Option.None<Guid>();

        return (accountId, listed is Ok<IReadOnlyList<SyncScope>, StoreError> ok ? FolderPathOf(ok.Value, progress.RemoteRootId) : Option.None<string>());
    }

    private static Option<string> FolderPathOf(IReadOnlyList<SyncScope> scopeList, RemoteItemId remoteRootId)
        => scopeList.Where(scope => scope.RemoteRootId == remoteRootId).Select(scope => Option.Some(scope.Path.Value ?? string.Empty)).FirstOrDefault(Option.None<string>());

    private async Task PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        if (await server.PublishAsync(@event, cancellationToken) is Fail<Unit, IpcError> fail) DaemonLog.PublishFailed(logger, typeof(TEvent).Name, fail.Error.Value, ErrorInfo.CodeOf(fail.Error.Value));
    }
}
