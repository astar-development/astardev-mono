using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Changes one folder's effective selection, adding an exclusion when it is covered by a selected ancestor.</summary>
internal sealed class SetSyncScopeSelectionHandler(ISyncScopeUpsertStore store, IJobAccounts jobAccounts, ICloudProvider provider, SyncRunner runner, LocalObservationRunner observation, OperationScheduler scheduler, AuditJournal audit, ILogger<SetSyncScopeSelectionHandler> logger)
{
    /// <summary>Sets a folder's selection and wakes the job so the change takes effect.</summary>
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
            switch (await RemoteFolderPaths.FindAsync(provider, account, new RemoteItemId(command.RemoteRootId), cancellationToken))
            {
                case Ok<RelativePath, ProviderError> path:
                    switch (await store.ListAsync(jobId, cancellationToken))
                    {
                        case Ok<IReadOnlyList<SyncScope>, StoreError> ok:
                            switch (await ApplyAsync(command, path.Value, ok.Value, cancellationToken))
                            {
                                case Ok<ScopeUpdate, StoreError> changed:
                                    update = changed.Value;
                                    break;
                                case Fail<ScopeUpdate, StoreError> failed:
                                    return Reject(StoreErrorMessages.Describe(failed.Error, "updated", "folder selection"), ErrorInfo.CodeOf(failed.Error.Value));
                                default:
                                    throw new InvalidOperationException("Unexpected result type.");
                            }
                            break;
                        case Fail<IReadOnlyList<SyncScope>, StoreError> fail:
                            return Reject(StoreErrorMessages.Describe(fail.Error, "read", "folder selection"), ErrorInfo.CodeOf(fail.Error.Value));
                        default:
                            throw new InvalidOperationException("Unexpected result type.");
                    }
                    break;
                case Fail<RelativePath, ProviderError> fail:
                    return Reject(ProviderErrorMessages.Describe(fail.Error), ErrorInfo.CodeOf(fail.Error.Value));
                default:
                    throw new InvalidOperationException("Unexpected result type.");
            }
        }
        finally
        {
            scheduler.ResumeJob(jobId);
        }

        if (!update.Changed) return new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Accepted));

        if (await runner.StartAsync(jobId, cancellationToken) is Fail<Unit, StoreError> crawlFail) return Reject(StoreErrorMessages.Describe(crawlFail.Error, "read", "sync job"), ErrorInfo.CodeOf(crawlFail.Error.Value));
        if (await observation.StartAsync(jobId, cancellationToken) is Fail<Unit, StoreError> observationFail) return Reject(StoreErrorMessages.Describe(observationFail.Error, "read", "sync job"), ErrorInfo.CodeOf(observationFail.Error.Value));

        await audit.RecordAsync(update.EventName, command.SyncJobId, new { syncJobId = command.SyncJobId, remoteRootId = command.RemoteRootId, selected = command.Selected }, cancellationToken);

        return new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Accepted));
    }

    private async Task<Result<ScopeUpdate, StoreError>> ApplyAsync(SetSyncScopeSelection command, RelativePath path, IReadOnlyList<SyncScope> scopes, CancellationToken cancellationToken)
    {
        var jobId = new SyncJobId(command.SyncJobId);
        var folderId = new RemoteItemId(command.RemoteRootId);
        var selected = ScopeCoverage.Covers(scopes, path);
        if (selected == command.Selected) return new Ok<ScopeUpdate, StoreError>(new ScopeUpdate(false, string.Empty));

        var parentPath = new RelativePath(ParentPath(path.Value));
        var parentSelected = ScopeCoverage.Covers(scopes, parentPath);
        if (command.Selected && parentSelected)
        {
            return await RemoveAsync(new SyncScope(jobId, folderId, path), "SyncScopeRemoved", cancellationToken);
        }

        var desired = new SyncScope(jobId, folderId, path) { IsExcluded = !command.Selected };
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
            Ok<Unit, StoreError> => new Ok<ScopeUpdate, StoreError>(new ScopeUpdate(true, eventName)),
            Fail<Unit, StoreError> fail => new Fail<ScopeUpdate, StoreError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<ScopeUpdate, StoreError>> RemoveAsync(SyncScope scope, string eventName, CancellationToken cancellationToken)
        => await store.RemoveAsync(scope, cancellationToken) switch
        {
            Ok<Unit, StoreError> => new Ok<ScopeUpdate, StoreError>(new ScopeUpdate(true, eventName)),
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

    private sealed record ScopeUpdate(bool Changed, string EventName);
}
