using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Changes one folder's or file's effective selection, adding an exclusion when it is covered by a selected ancestor.</summary>
internal sealed class SetSyncScopeSelectionHandler(
    ISyncScopeUpsertStore store,
    IJobAccounts jobAccounts,
    ICloudProvider provider,
    SyncRunner runner,
    LocalObservationRunner observation,
    OperationScheduler scheduler,
    IOperationQueuePruner queuePruner,
    AuditJournal audit,
    ILogger<SetSyncScopeSelectionHandler> logger)
{
    /// <summary>Sets a folder's or file's selection and wakes the job so the change takes effect.</summary>
    public async Task<Result<CommandResult, IpcError>> HandleAsync(SetSyncScopeSelection command, CancellationToken cancellationToken)
        => await jobAccounts.AccountIdentifierAsync(new SyncJobId(command.SyncJobId), cancellationToken) switch
        {
            Ok<string, StoreError> account => await SetForAccountAsync(account.Value, command, cancellationToken),
            Fail<string, StoreError> fail => Reject(StoreErrorMessages.Describe(fail.Error, "read", "sync job"), ErrorInfo.CodeOf(fail.Error.Value)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<CommandResult, IpcError>> SetForAccountAsync(string account, SetSyncScopeSelection command, CancellationToken cancellationToken)
    {
        var jobId = new SyncJobId(command.SyncJobId);
        await scheduler.PauseJobAsync(jobId, cancellationToken);

        ScopeUpdate update;
        try
        {
            switch (await UpdateSelectionAsync(account, command, jobId, cancellationToken))
            {
                case Ok<ScopeUpdate, SelectionFailure> changed:
                    update = changed.Value;
                    break;
                case Fail<ScopeUpdate, SelectionFailure> failed:
                    return Reject(failed.Error.Message, failed.Error.Code);
                default:
                    throw new InvalidOperationException("Unexpected result type.");
            }
        }
        finally
        {
            scheduler.ResumeJob(jobId);
        }

        if (!command.Selected && await queuePruner.DiscardPendingInSubtreeAsync(jobId, update.Path, cancellationToken) is Fail<int, StoreError> pruneFail)
            return Reject(StoreErrorMessages.Describe(pruneFail.Error, "removed", "pending sync operations"), ErrorInfo.CodeOf(pruneFail.Error.Value));

        if (!update.Changed) return new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Accepted));

        if (await runner.StartAsync(jobId, cancellationToken) is Fail<Unit, StoreError> crawlFail) return Reject(StoreErrorMessages.Describe(crawlFail.Error, "read", "sync job"), ErrorInfo.CodeOf(crawlFail.Error.Value));
        if (await observation.StartAsync(jobId, cancellationToken) is Fail<Unit, StoreError> observationFail) return Reject(StoreErrorMessages.Describe(observationFail.Error, "read", "sync job"), ErrorInfo.CodeOf(observationFail.Error.Value));

        await audit.RecordAsync(update.EventName, command.SyncJobId, new { syncJobId = command.SyncJobId, remoteRootId = command.RemoteRootId, selected = command.Selected }, cancellationToken);

        return new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Accepted));
    }

    private async Task<Result<ScopeUpdate, SelectionFailure>> UpdateSelectionAsync(string account, SetSyncScopeSelection command, SyncJobId jobId, CancellationToken cancellationToken)
    {
        return await ScopeTargets.FindAsync(provider, account, new RemoteItemId(command.RemoteRootId), cancellationToken) switch
        {
            Ok<ScopeTarget, ProviderError> target => await UpdateStoredSelectionAsync(command, jobId, target.Value, cancellationToken),
            Fail<ScopeTarget, ProviderError> fail => new Fail<ScopeUpdate, SelectionFailure>(new SelectionFailure(ProviderErrorMessages.Describe(fail.Error), ErrorInfo.CodeOf(fail.Error.Value))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<ScopeUpdate, SelectionFailure>> UpdateStoredSelectionAsync(SetSyncScopeSelection command, SyncJobId jobId, ScopeTarget target, CancellationToken cancellationToken)
    {
        return await store.ListAsync(jobId, cancellationToken) switch
        {
            Ok<IReadOnlyList<SyncScope>, StoreError> ok => await ApplyAsync(command, target, ok.Value, cancellationToken) switch
            {
                Ok<ScopeUpdate, StoreError> changed => new Ok<ScopeUpdate, SelectionFailure>(changed.Value),
                Fail<ScopeUpdate, StoreError> fail => new Fail<ScopeUpdate, SelectionFailure>(new SelectionFailure(StoreErrorMessages.Describe(fail.Error, "updated", "folder selection"), ErrorInfo.CodeOf(fail.Error.Value))),
                _ => throw new InvalidOperationException("Unexpected result type.")
            },
            Fail<IReadOnlyList<SyncScope>, StoreError> fail => new Fail<ScopeUpdate, SelectionFailure>(new SelectionFailure(StoreErrorMessages.Describe(fail.Error, "read", "folder selection"), ErrorInfo.CodeOf(fail.Error.Value))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<ScopeUpdate, StoreError>> ApplyAsync(SetSyncScopeSelection command, ScopeTarget target, IReadOnlyList<SyncScope> scopes, CancellationToken cancellationToken)
    {
        var jobId = new SyncJobId(command.SyncJobId);
        var path = target.Path;
        // A replaced file has a new id at the same path, so its stored scope is found by path.
        var folderId = scopes.FirstOrDefault(scope => scope.IsFile && target.IsFile && scope.Path == path)?.RemoteRootId ?? new RemoteItemId(command.RemoteRootId);
        var selected = ScopeCoverage.Covers(scopes, path);
        if (selected == command.Selected) return new Ok<ScopeUpdate, StoreError>(new ScopeUpdate(false, string.Empty, path));

        var parentPath = new RelativePath(ParentPath(path.Value));
        var parentSelected = ScopeCoverage.Covers(scopes, parentPath);
        if (command.Selected && parentSelected)
        {
            return await RemoveAsync(new SyncScope(jobId, folderId, path), "SyncScopeRemoved", cancellationToken);
        }

        var desired = new SyncScope(jobId, folderId, path) { IsExcluded = !command.Selected, IsFile = target.IsFile };
        if (!command.Selected && parentSelected)
        {
            return await UpsertAsync(desired, "SyncScopeExcluded", cancellationToken);
        }

        return command.Selected
            ? await UpsertAsync(desired, "SyncScopeAdded", cancellationToken)
            : await RemoveAsync(desired, "SyncScopeRemoved", cancellationToken);
    }

    private async Task<Result<ScopeUpdate, StoreError>> UpsertAsync(SyncScope scope, string eventName, CancellationToken cancellationToken)
        => await store.UpsertAsync(scope, cancellationToken) switch
        {
            Ok<Unit, StoreError> => new Ok<ScopeUpdate, StoreError>(new ScopeUpdate(true, eventName, scope.Path)),
            Fail<Unit, StoreError> fail => new Fail<ScopeUpdate, StoreError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<ScopeUpdate, StoreError>> RemoveAsync(SyncScope scope, string eventName, CancellationToken cancellationToken)
        => await store.RemoveAsync(scope, cancellationToken) switch
        {
            Ok<Unit, StoreError> => new Ok<ScopeUpdate, StoreError>(new ScopeUpdate(true, eventName, scope.Path)),
            Fail<Unit, StoreError> fail => new Fail<ScopeUpdate, StoreError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private static string ParentPath(string? path)
    {
        if (string.IsNullOrEmpty(path)) return string.Empty;
        var separator = path.LastIndexOf('/');

        return separator < 0 ? string.Empty : path[..separator];
    }

    private Ok<CommandResult, IpcError> Reject(string message, ErrorCode errorCode)
    {
        DaemonLog.AddSyncScopeFailed(logger, message, errorCode);

        return new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Rejected, message));
    }

    private sealed record ScopeUpdate(bool Changed, string EventName, RelativePath Path);
    private sealed record SelectionFailure(string Message, ErrorCode Code);
}
