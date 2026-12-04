using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon;

/// <summary>
/// Answers <see cref="RemoveDuplicateCopies"/> by moving the chosen copies to the desktop trash through the <see cref="IFileTrash"/>; the sync pipeline then deletes them from the cloud, so no provider is called here.
/// Each group is read again from the <see cref="IDuplicateStore"/> and checked on disk first; a group that would lose every copy, or whose files no longer match, loses nothing. Holds the latest removal's result for <see cref="GetDuplicateRemoval"/>.
/// </summary>
internal sealed class RemoveDuplicateCopiesHandler(IDuplicateStore duplicates, IFileTrash trash, IDatabaseState databaseState, AuditJournal audit, ILogger<RemoveDuplicateCopiesHandler> logger)
{
    private const string RemovedEvent = "DuplicateCopyRemoved";

    private readonly Lock gate = new();
    private (Guid Id, DuplicateRemovalView View)? latest;

    /// <summary>Tries every group in turn; one that fails does not stop the others.</summary>
    /// <returns>
    /// <see cref="CommandOutcome.Accepted"/> once every group was tried, <see cref="CommandOutcome.Rejected"/> with a message for the user in recovery mode or when files cannot be trashed here,
    /// or <see cref="CommandOutcome.ValidationError"/> when a group names no copy. Cancellation propagates as <see cref="OperationCanceledException"/>.
    /// </returns>
    public async Task<Result<CommandResult, IpcError>> HandleAsync(RemoveDuplicateCopies command, CancellationToken cancellationToken)
    {
        if (command.Groups.Count == 0 || command.Groups.Any(group => group.ItemIds.Count == 0)) return Answer(CommandOutcome.ValidationError, "Choose at least one copy to remove.");
        if (databaseState.Mode == DatabaseMode.Recovery) return Answer(CommandOutcome.Rejected, "Duplicates cannot be removed while the database is in recovery mode.");
        if (trash.Support != DuplicateRemovalSupport.Available) return Answer(CommandOutcome.Rejected, "Files cannot be moved to the trash on this machine.");

        var results = new List<DuplicateCopyRemovalView>();
        foreach (var group in command.Groups) results.AddRange(await RemoveAsync(group, cancellationToken));

        lock (gate) latest = (command.RemovalId, new DuplicateRemovalView(results));

        return Answer(CommandOutcome.Accepted);
    }

    /// <summary>Returns what the latest removal did to each file.</summary>
    /// <returns>The result, or <see cref="HandlerFailed"/> when the removal asked for is not the latest.</returns>
    public Task<Result<DuplicateRemovalView, IpcError>> HandleAsync(GetDuplicateRemoval query, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            return Task.FromResult<Result<DuplicateRemovalView, IpcError>>(latest is { } held && held.Id == query.RemovalId
                ? new Ok<DuplicateRemovalView, IpcError>(held.View)
                : new Fail<DuplicateRemovalView, IpcError>(new HandlerFailed("The result of that removal is no longer available.")));
        }
    }

    /// <summary>Says whether files can be trashed on this machine.</summary>
    /// <returns>The support; never fails.</returns>
    public Task<Result<DuplicateRemovalSupportView, IpcError>> HandleAsync(GetDuplicateRemovalSupport query, CancellationToken cancellationToken)
        => Task.FromResult<Result<DuplicateRemovalSupportView, IpcError>>(new Ok<DuplicateRemovalSupportView, IpcError>(new DuplicateRemovalSupportView(trash.Support)));

    private async Task<IReadOnlyList<DuplicateCopyRemovalView>> RemoveAsync(DuplicateRemovalGroup group, CancellationToken cancellationToken)
    {
        var key = new DuplicateGroupKey(new AccountId(group.AccountId), group.Size, group.Hash);
        Guid[] chosen = [.. group.ItemIds.Distinct()];

        return await duplicates.ListCopiesAsync(key, 0, int.MaxValue, cancellationToken) switch
        {
            Ok<Page<DuplicateCopy>, StoreError> copies => await RemoveAsync(key, chosen, copies.Value.Items.ToDictionary(copy => copy.ItemId.Value), cancellationToken),
            Fail<Page<DuplicateCopy>, StoreError> fail => Untouched(chosen, new Dictionary<Guid, DuplicateCopy>(), DuplicateRemovalOutcome.Failed, StoreErrorMessages.Describe(fail.Error, "read", "duplicate files")),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<IReadOnlyList<DuplicateCopyRemovalView>> RemoveAsync(DuplicateGroupKey key, Guid[] chosen, Dictionary<Guid, DuplicateCopy> copies, CancellationToken cancellationToken)
    {
        if (chosen.Any(id => !copies.ContainsKey(id))) return Untouched(chosen, copies, DuplicateRemovalOutcome.GroupChanged);
        if (chosen.Length >= copies.Count) return Untouched(chosen, copies, DuplicateRemovalOutcome.EveryCopyChosen);

        foreach (var id in chosen)
        {
            if (!await MatchesAsync(copies[id], key, cancellationToken)) return Untouched(chosen, copies, DuplicateRemovalOutcome.GroupChanged);
        }

        if (!await AnyKeptMatchesAsync(key, chosen, copies, cancellationToken)) return Untouched(chosen, copies, DuplicateRemovalOutcome.GroupChanged);

        var results = new List<DuplicateCopyRemovalView>(chosen.Length);
        foreach (var id in chosen) results.Add(await TrashAsync(key, copies[id], cancellationToken));

        return results;
    }

    private static async Task<bool> AnyKeptMatchesAsync(DuplicateGroupKey key, Guid[] chosen, Dictionary<Guid, DuplicateCopy> copies, CancellationToken cancellationToken)
    {
        foreach (var kept in copies.Values.Where(copy => !chosen.Contains(copy.ItemId.Value)))
        {
            if (await MatchesAsync(kept, key, cancellationToken)) return true;
        }

        return false;
    }

    // Reads the disk, not the index: the stored hash may be stale.
    private static async Task<bool> MatchesAsync(DuplicateCopy copy, DuplicateGroupKey key, CancellationToken cancellationToken)
    {
        var path = FullPath(copy);
        var file = new FileInfo(path);
        if (!file.Exists || file.LinkTarget is not null || file.Length != key.Size) return false;

        return await LocalContentHash.ComputeAsync(path, cancellationToken) is Option<ContentFingerprint>.Some hash && hash.Value.Value == key.Hash;
    }

    private async Task<DuplicateCopyRemovalView> TrashAsync(DuplicateGroupKey key, DuplicateCopy copy, CancellationToken cancellationToken)
    {
        switch (await trash.TrashAsync(FullPath(copy), cancellationToken))
        {
            case Fail<Unit, TrashFailed> fail:
                DaemonLog.DuplicateCopyNotTrashed(logger, fail.Error.Code);

                return new DuplicateCopyRemovalView(copy.ItemId.Value, copy.Path.Value, DuplicateRemovalOutcome.TrashFailed, fail.Error.Reason);
            default:
                DaemonLog.DuplicateCopyTrashed(logger);
                // The file is already in the trash, so the audit entry is written even if the caller has gone.
                await audit.RecordAsync(RemovedEvent, copy.ItemId.Value, new { itemId = copy.ItemId.Value, accountId = key.AccountId.Value, path = copy.Path.Value, size = key.Size, hash = key.Hash }, CancellationToken.None);

                return new DuplicateCopyRemovalView(copy.ItemId.Value, copy.Path.Value, DuplicateRemovalOutcome.Removed);
        }
    }

    private List<DuplicateCopyRemovalView> Untouched(Guid[] chosen, Dictionary<Guid, DuplicateCopy> copies, DuplicateRemovalOutcome outcome, string? detail = null)
    {
        DaemonLog.DuplicateGroupUntouched(logger, outcome);

        return [.. chosen.Select(id => new DuplicateCopyRemovalView(id, copies.TryGetValue(id, out var copy) ? copy.Path.Value : string.Empty, outcome, detail))];
    }

    private static string FullPath(DuplicateCopy copy) => Path.Combine(copy.LocalRootPath, copy.Path.Value);

    private static Ok<CommandResult, IpcError> Answer(CommandOutcome outcome, string? message = null) => new(new CommandResult(outcome, message));
}
