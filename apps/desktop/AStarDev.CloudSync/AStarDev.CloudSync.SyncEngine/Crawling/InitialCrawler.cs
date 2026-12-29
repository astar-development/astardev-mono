using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Observability;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>
/// Lists every selected scope of a job through <see cref="ICloudProvider"/> and stores the items page by page, with a checkpoint saved in the same write as each page.
/// A restart therefore continues from the last stored page instead of starting again, and no more than one page is ever held in memory.
/// </summary>
internal sealed class InitialCrawler(CrawlContext context, TimeProvider timeProvider, ILogger<InitialCrawler> logger)
{
    /// <summary>Crawls each scope of the job in order. A scope that fails keeps its checkpoint and the others still run; a scope that already completed is skipped.</summary>
    /// <param name="syncJobId">The job whose scopes to crawl.</param>
    /// <param name="cancellationToken">Cancelling stops after the current page is stored and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>How many scopes completed and how many failed, or <see cref="StorageFailed"/> when the scopes cannot be read.</returns>
    public async Task<Result<CrawlSummary, StoreError>> CrawlAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
        => await context.Scopes.ListAsync(syncJobId, cancellationToken) switch
        {
            Ok<IReadOnlyList<SyncScope>, StoreError> ok => new Ok<CrawlSummary, StoreError>(await CrawlScopesAsync([.. ok.Value.Where(scope => !scope.IsExcluded)], cancellationToken)),
            Fail<IReadOnlyList<SyncScope>, StoreError> fail => new Fail<CrawlSummary, StoreError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    /// <summary>Crawls one scope, continuing from its checkpoint; a completed scope is skipped. Used to list a scope again after <see cref="IItemIndexStore.ResetScopeAsync"/>.</summary>
    /// <param name="scope">The scope to crawl.</param>
    /// <param name="cancellationToken">Cancelling stops after the current page is stored and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns><see langword="true"/> when the scope is completed; <see langword="false"/> when it stopped on an error and kept its checkpoint.</returns>
    public Task<bool> CrawlScopeAsync(SyncScope scope, CancellationToken cancellationToken)
        => CrawlScopeAsync(scope, new CrawlProgressThrottle(ApplicationConstants.ProgressInterval, timeProvider), cancellationToken);

    private async Task<CrawlSummary> CrawlScopesAsync(IReadOnlyList<SyncScope> selected, CancellationToken cancellationToken)
    {
        var throttle = new CrawlProgressThrottle(ApplicationConstants.ProgressInterval, timeProvider);
        var completed = 0;

        foreach (var scope in selected)
        {
            if (await CrawlScopeAsync(scope, throttle, cancellationToken)) completed++;
        }

        return new CrawlSummary(completed, selected.Count - completed);
    }

    private async Task<bool> CrawlScopeAsync(SyncScope scope, CrawlProgressThrottle throttle, CancellationToken cancellationToken)
    {
        using var span = SyncEngineTelemetry.StartScope(scope.RemoteRootId.Value);
        using var correlation = CorrelationScope.Begin(logger, syncJobId: scope.SyncJobId.Value.ToString(), remoteItemId: scope.RemoteRootId.Value);
        var started = timeProvider.GetTimestamp();
        var succeeded = await context.Index.GetCheckpointAsync(scope, cancellationToken) switch
        {
            Ok<CrawlCheckpoint, StoreError> ok => ok.Value.Completed || await CrawlPagesAsync(scope, ok.Value, throttle, cancellationToken),
            Fail<CrawlCheckpoint, StoreError> fail => Failed(scope, Reason(fail.Error.Value), ErrorInfo.CodeOf(fail.Error.Value)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
        SyncEngineTelemetry.RecordDuration(timeProvider.GetElapsedTime(started));
        if (!succeeded) await context.Progress.ReportAsync(new CrawlProgress(scope.SyncJobId, scope.RemoteRootId, 0, false, Failed: true), cancellationToken);

        return succeeded;
    }

    private async Task<bool> CrawlPagesAsync(SyncScope scope, CrawlCheckpoint start, CrawlProgressThrottle throttle, CancellationToken cancellationToken)
        => await context.Accounts.AccountIdentifierAsync(scope.SyncJobId, cancellationToken) switch
        {
            Ok<string, StoreError> account => await CrawlAccountPagesAsync(account.Value, scope, start, throttle, cancellationToken),
            Fail<string, StoreError> fail => Failed(scope, Reason(fail.Error.Value), ErrorInfo.CodeOf(fail.Error.Value)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<bool> CrawlAccountPagesAsync(string account, SyncScope scope, CrawlCheckpoint start, CrawlProgressThrottle throttle, CancellationToken cancellationToken)
    {
        var current = start;

        while (!current.Completed)
        {
            if (await CrawlPageAsync(account, scope, current, throttle, cancellationToken) is not Ok<CrawlCheckpoint, CrawlFailure> next) return false;

            current = next.Value;
        }

        return true;
    }

    private async Task<Result<CrawlCheckpoint, CrawlFailure>> CrawlPageAsync(string account, SyncScope scope, CrawlCheckpoint current, CrawlProgressThrottle throttle, CancellationToken cancellationToken)
    {
        using var span = SyncEngineTelemetry.StartPage();
        var stored = await FetchPageAsync(account, scope, current, 1, cancellationToken) switch
        {
            Ok<ProviderSnapshotPage, ProviderError> ok => await StorePageAsync(scope, current, ok.Value, throttle, cancellationToken),
            Fail<ProviderSnapshotPage, ProviderError> fail => new Fail<CrawlCheckpoint, CrawlFailure>(new CrawlFailure(Reason(fail.Error.Value), ErrorInfo.CodeOf(fail.Error.Value))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

        if (stored is Fail<CrawlCheckpoint, CrawlFailure> failed) Failed(scope, failed.Error.Reason, failed.Error.Code);

        return stored;
    }

    private async Task<Result<CrawlCheckpoint, CrawlFailure>> StorePageAsync(SyncScope scope, CrawlCheckpoint current, ProviderSnapshotPage page, CrawlProgressThrottle throttle, CancellationToken cancellationToken)
    {
        var last = page.ResumeToken is null;
        var next = new CrawlCheckpoint(page.ResumeToken, current.ItemsIndexed + page.Items.Count, last, last ? page.DeltaToken : null);

        if (await context.Index.SavePageAsync(scope, page.Items, next, timeProvider.GetUtcNow(), cancellationToken) is Fail<Unit, StoreError> fail) return new Fail<CrawlCheckpoint, CrawlFailure>(new CrawlFailure(fail.Error.ToString()!, ErrorInfo.CodeOf(fail.Error.Value)));

        SyncEngineTelemetry.RecordIndexed(page.Items.Count);
        if (last || throttle.TryAdmit()) await context.Progress.ReportAsync(Measured(scope, next, page.TotalItems), cancellationToken);

        return new Ok<CrawlCheckpoint, CrawlFailure>(next);
    }

    private static CrawlProgress Measured(SyncScope scope, CrawlCheckpoint checkpoint, long? total) => new(scope.SyncJobId, scope.RemoteRootId, checkpoint.ItemsIndexed, checkpoint.Completed, total);

    private async Task<Result<ProviderSnapshotPage, ProviderError>> FetchPageAsync(string account, SyncScope scope, CrawlCheckpoint current, int attempt, CancellationToken cancellationToken)
    {
        if (scope.IsFile) return new Ok<ProviderSnapshotPage, ProviderError>(FileScopePages.Listing);

        var page = await context.Provider.GetSnapshotAsync(account, scope.RemoteRootId, current.ResumeToken, cancellationToken);
        if (page is not Fail<ProviderSnapshotPage, ProviderError> fail || attempt == ApplicationConstants.MaxPageAttempts || RetryDelay(fail.Error, attempt) is not Option<TimeSpan>.Some delay) return page;

        EngineLog.ListingRetrying(logger, scope.RemoteRootId.Value, delay.Value, attempt, fail.Error.Value, ErrorInfo.CodeOf(fail.Error.Value));
        await context.Progress.ReportAsync(new CrawlProgress(scope.SyncJobId, scope.RemoteRootId, current.ItemsIndexed, false, RetryIn: delay.Value), cancellationToken);
        await Task.Delay(delay.Value, timeProvider, cancellationToken);

        return await FetchPageAsync(account, scope, current, attempt + 1, cancellationToken);
    }

    private static Option<TimeSpan> RetryDelay(ProviderError error, int attempt) => error switch
    {
        RateLimited limited => Option.Some(limited.RetryAfter),
        Transient => Option.Some(ApplicationConstants.RetryBaseDelay * Math.Pow(2, attempt - 1)),
        AuthenticationFailed => Option.None<TimeSpan>(),
        Permanent => Option.None<TimeSpan>(),
        InvalidDeltaToken => Option.None<TimeSpan>()
    };

    private static string Reason(object? error) => $"{error}";

    private bool Failed(SyncScope scope, string reason, ErrorCode errorCode)
    {
        EngineLog.CrawlStopped(logger, scope.RemoteRootId.Value, scope.SyncJobId.Value, reason, errorCode);

        return false;
    }
}
