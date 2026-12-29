using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Observability;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>
/// Brings the stored items and remote snapshots of a crawled scope up to date with the provider's delta pages. It only records remote state; no operation is created or run.
/// Each page is stored together with the token that follows it, so a failure leaves the old token and the next run asks again from there.
/// </summary>
internal sealed class DeltaProcessingService(CrawlContext context, InitialCrawler crawler, JobDiskGate gate, TimeProvider timeProvider, ILogger<DeltaProcessingService> logger)
{
    /// <summary>Processes every scope of the job in order. A scope that fails keeps its old token and the others still run.</summary>
    /// <param name="syncJobId">The job whose scopes to process.</param>
    /// <param name="cancellationToken">Cancelling stops after the current page is stored and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success once every scope was tried, or <see cref="StorageFailed"/> when the scopes cannot be read.</returns>
    public async Task<Result<Unit, StoreError>> ProcessJobAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
        => await context.Scopes.ListAsync(syncJobId, cancellationToken) switch
        {
            Ok<IReadOnlyList<SyncScope>, StoreError> ok => await ProcessScopesAsync(ok.Value, cancellationToken),
            Fail<IReadOnlyList<SyncScope>, StoreError> fail => new Fail<Unit, StoreError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    /// <summary>Applies every pending delta page of one scope.</summary>
    /// <param name="scope">The scope to bring up to date. Its crawl must have completed and the provider must have given a delta token.</param>
    /// <param name="cancellationToken">Cancelling stops after the current page is stored and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>How many changes were applied, <see cref="ScopeNotReady"/> before the crawl completed, <see cref="DeltaProviderFailed"/>, <see cref="DeltaStoreFailed"/> or <see cref="ReindexFailed"/>. An invalid token lists this scope again through the crawler, once, and applies the deltas from
    /// the new token. Safe to call again after a failure.</returns>
    public async Task<Result<int, DeltaError>> ProcessScopeAsync(SyncScope scope, CancellationToken cancellationToken)
        => await context.Index.GetCheckpointAsync(scope, cancellationToken) switch
        {
            Ok<CrawlCheckpoint, StoreError> { Value: { Completed: true, DeltaToken: { } token } checkpoint } => await ApplyReportingAsync(scope, checkpoint, token, cancellationToken),
            Ok<CrawlCheckpoint, StoreError> => new Fail<int, DeltaError>(new ScopeNotReady(scope)),
            Fail<CrawlCheckpoint, StoreError> fail => new Fail<int, DeltaError>(new DeltaStoreFailed(fail.Error)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<int, DeltaError>> ApplyReportingAsync(SyncScope scope, CrawlCheckpoint checkpoint, DeltaToken token, CancellationToken cancellationToken)
    {
        await context.Progress.ReportAsync(new CrawlProgress(scope.SyncJobId, scope.RemoteRootId, checkpoint.ItemsIndexed, false, Delta: true), cancellationToken);
        var started = timeProvider.GetTimestamp();
        using var span = WorkflowTelemetry.StartDeltaScope(scope.SyncJobId, scope.RemoteRootId);
        using var correlation = CorrelationScope.Begin(logger, syncJobId: scope.SyncJobId.Value.ToString(), remoteItemId: scope.RemoteRootId.Value);
        var outcome = await ApplyPagesAsync(scope, token, cancellationToken);
        if (outcome is Fail<int, DeltaError> { Error.Value: DeltaProviderFailed { Error.Value: InvalidDeltaToken invalid } })
        {
            outcome = await ReindexAsync(scope, invalid.Code, cancellationToken);
            if (outcome is Ok<int, DeltaError>) SyncLog.DeltaTokenRefreshed(logger, scope.RemoteRootId.Value, scope.SyncJobId.Value);
        }

        if (outcome is Ok<int, DeltaError> applied)
        {
            SyncLog.DeltaProcessingFinished(logger, scope.RemoteRootId.Value, scope.SyncJobId.Value, applied.Value);
            span?.SetTag("cloudsync.delta.changes", applied.Value);
        }
        else if (outcome is Fail<int, DeltaError> failed) WorkflowTelemetry.Fail(span, failed.Error.Value?.GetType().Name ?? "unknown", "Delta processing stopped; the token is kept.");

        PerformanceMetrics.Shared.RecordDelta(timeProvider.GetElapsedTime(started));

        var succeeded = outcome is Ok<int, DeltaError>;
        await context.Progress.ReportAsync(new CrawlProgress(scope.SyncJobId, scope.RemoteRootId, checkpoint.ItemsIndexed, succeeded, Failed: !succeeded, Delta: true), cancellationToken);

        return outcome;
    }

    private async Task<Result<int, DeltaError>> ReindexAsync(SyncScope scope, ErrorCode errorCode, CancellationToken cancellationToken)
    {
        SyncLog.DeltaTokenInvalid(logger, scope.RemoteRootId.Value, scope.SyncJobId.Value, errorCode);

        if (await context.Index.ResetScopeAsync(scope, cancellationToken) is Fail<Unit, StoreError> reset) return new Fail<int, DeltaError>(new DeltaStoreFailed(reset.Error));

        if (!await crawler.CrawlScopeAsync(scope, cancellationToken)) return new Fail<int, DeltaError>(new ReindexFailed(scope));

        return await context.Index.GetCheckpointAsync(scope, cancellationToken) switch
        {
            Ok<CrawlCheckpoint, StoreError> { Value: { Completed: true, DeltaToken: { } fresh } } => await ApplyPagesAsync(scope, fresh, cancellationToken),
            Ok<CrawlCheckpoint, StoreError> => new Fail<int, DeltaError>(new ReindexFailed(scope)),
            Fail<CrawlCheckpoint, StoreError> fail => new Fail<int, DeltaError>(new DeltaStoreFailed(fail.Error)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<Unit, StoreError>> ProcessScopesAsync(IReadOnlyList<SyncScope> selected, CancellationToken cancellationToken)
    {
        // Files last: a folder scope first reports a renamed folder, so a selected file below it is not moved on its own.
        foreach (var scope in selected.Where(scope => !scope.IsExcluded).OrderBy(scope => scope.IsFile))
        {
            if (await ProcessScopeAsync(scope, cancellationToken) is Fail<int, DeltaError> failed) EngineLog.DeltaProcessingStopped(logger, scope.RemoteRootId.Value, scope.SyncJobId.Value, failed.Error.Value, ErrorInfo.CodeOf(failed.Error.Value));
        }

        return new Ok<Unit, StoreError>(Unit.Instance);
    }

    private async Task<Result<int, DeltaError>> ApplyPagesAsync(SyncScope scope, DeltaToken token, CancellationToken cancellationToken)
    {
        var account = await context.Accounts.AccountIdentifierAsync(scope.SyncJobId, cancellationToken);
        if (account is Fail<string, StoreError> unknown) return new Fail<int, DeltaError>(new DeltaStoreFailed(unknown.Error));
        if (account is not Ok<string, StoreError> owner) throw new InvalidOperationException("Unexpected result type.");

        string? resume = null;
        var applied = 0;

        do
        {
            var next = await ApplyPageAsync(owner.Value, scope, token, resume, cancellationToken);
            if (next is Fail<(int Applied, string? Resume), DeltaError> failed) return new Fail<int, DeltaError>(failed.Error);

            if (next is Ok<(int Applied, string? Resume), DeltaError> page)
            {
                applied += page.Value.Applied;
                resume = page.Value.Resume;
            }
        }
        while (resume is not null);

        return new Ok<int, DeltaError>(applied);
    }

    private async Task<Result<(int Applied, string? Resume), DeltaError>> ApplyPageAsync(string account, SyncScope scope, DeltaToken token, string? resume, CancellationToken cancellationToken)
    {
        using var span = WorkflowTelemetry.StartDeltaPage(scope.SyncJobId);
        var outcome = await FetchPageAsync(account, scope, token, resume, cancellationToken);
        if (outcome is Fail<(int Applied, string? Resume), DeltaError> failed) WorkflowTelemetry.Fail(span, failed.Error.Value?.GetType().Name ?? "unknown", "The delta page could not be fetched or stored.");

        return outcome;
    }

    private async Task<Result<(int Applied, string? Resume), DeltaError>> FetchPageAsync(string account, SyncScope scope, DeltaToken token, string? resume, CancellationToken cancellationToken)
        => await (scope.IsFile
            ? FileScopePages.ChangesAsync(context.Provider, account, scope, token, cancellationToken)
            : context.Provider.GetDeltasAsync(account, scope.RemoteRootId, token, resume, cancellationToken)) switch
        {
            Ok<ProviderDeltaPage, ProviderError> ok => await StorePageAsync(scope, ok.Value, cancellationToken),
            Fail<ProviderDeltaPage, ProviderError> fail => new Fail<(int Applied, string? Resume), DeltaError>(new DeltaProviderFailed(fail.Error)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<(int Applied, string? Resume), DeltaError>> StorePageAsync(SyncScope scope, ProviderDeltaPage page, CancellationToken cancellationToken)
        => await ApplyAsync(scope, page, cancellationToken) switch
        {
            Ok<Unit, StoreError> => new Ok<(int Applied, string? Resume), DeltaError>((page.Changes.Count, page.ResumeToken)),
            Fail<Unit, StoreError> fail => new Fail<(int Applied, string? Resume), DeltaError>(new DeltaStoreFailed(fail.Error)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    // A folder, or a file that is a scope, reported in the page may have been renamed, so no local scan may be half way through while the paths are rewritten.
    private async Task<Result<Unit, StoreError>> ApplyAsync(SyncScope scope, ProviderDeltaPage page, CancellationToken cancellationToken)
    {
        using var held = page.Changes.Any(change => change.Item?.ItemType == ItemType.Folder) || (scope.IsFile && page.Changes.Count > 0) ? await gate.EnterAsync(scope.SyncJobId, cancellationToken) : null;

        return await context.Index.ApplyDeltaPageAsync(scope, page.Changes, page.DeltaToken, timeProvider.GetUtcNow(), cancellationToken);
    }
}
