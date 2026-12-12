using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetDuplicateGroups"/> and <see cref="GetDuplicateCopies"/> from the <see cref="IDuplicateStore"/>, which reads stored hashes only. Both are refused in recovery mode.</summary>
internal sealed class DuplicateGroupsQuery(IDuplicateStore duplicates, IDatabaseState databaseState)
{
    // Kept small so the largest page of groups with long paths stays under the 1 MiB frame.
    private const int MaxGroupTake = 20;
    private const int MaxCopyTake = 5;
    private const int MaxCopiesPageTake = 100;
    private const int MaxNameLength = 255;
    private const string RecoveryMessage = "Duplicates cannot be listed while the database is in recovery mode.";

    /// <summary>Reads one page of the duplicate groups.</summary>
    /// <returns>The page; a negative skip counts as zero and each take is brought into its range. <see cref="HandlerFailed"/> in recovery mode or carrying the store's failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<DuplicateGroupsView, IpcError>> HandleAsync(GetDuplicateGroups query, CancellationToken cancellationToken)
    {
        if (databaseState.Mode == DatabaseMode.Recovery) return new Fail<DuplicateGroupsView, IpcError>(new HandlerFailed(RecoveryMessage));

        return await duplicates.ListGroupsAsync(Criteria(query), cancellationToken) switch
        {
            Ok<DuplicateGroupsPage, StoreError> page => new Ok<DuplicateGroupsView, IpcError>(new DuplicateGroupsView(page.Value.Total, page.Value.WastedBytes, page.Value.UnhashedFiles, [.. page.Value.Groups.Select(ToView)])),
            Fail<DuplicateGroupsPage, StoreError> fail => new Fail<DuplicateGroupsView, IpcError>(new HandlerFailed(StoreErrorMessages.Describe(fail.Error, "read", "duplicate files"))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    /// <summary>Reads one page of the copies of one group.</summary>
    /// <returns>The page; a negative skip counts as zero and the take is brought into 1 to 100. <see cref="HandlerFailed"/> in recovery mode or carrying the store's failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<DuplicateCopiesView, IpcError>> HandleAsync(GetDuplicateCopies query, CancellationToken cancellationToken)
    {
        if (databaseState.Mode == DatabaseMode.Recovery) return new Fail<DuplicateCopiesView, IpcError>(new HandlerFailed(RecoveryMessage));

        return await duplicates.ListCopiesAsync(new DuplicateGroupKey(new AccountId(query.AccountId), query.Size, query.Hash), Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxCopiesPageTake), cancellationToken) switch
        {
            Ok<Page<DuplicateCopy>, StoreError> page => new Ok<DuplicateCopiesView, IpcError>(new DuplicateCopiesView(page.Value.Total, [.. page.Value.Items.Select(ToView)])),
            Fail<Page<DuplicateCopy>, StoreError> fail => new Fail<DuplicateCopiesView, IpcError>(new HandlerFailed(StoreErrorMessages.Describe(fail.Error, "read", "duplicate files"))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    // A null name or term can arrive over the wire, so it counts as empty.
    private static DuplicateCriteria Criteria(GetDuplicateGroups query)
        => new(Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxGroupTake), Math.Clamp(query.CopyTake, 1, MaxCopyTake), Bounded(query.Name),
            query.MinimumSize, [.. (query.TermIds ?? []).Select(id => new TermId(id))], query.SmallerThan, Bounded(query.Term), query.IncludeFolders, query.TermInsideWords);

    private static string Bounded(string? text)
    {
        var value = text ?? string.Empty;

        return value.Length > MaxNameLength ? value[..MaxNameLength] : value;
    }

    private static DuplicateGroupView ToView(DuplicateGroup group)
        => new(group.Key.AccountId.Value, group.AccountName, group.Key.Size, group.Key.Hash, group.Copies.Total, group.WastedBytes, [.. group.Copies.Items.Select(ToView)]);

    private static DuplicateCopyView ToView(DuplicateCopy copy)
        => new(copy.ItemId.Value, copy.Path.Value, Path.Combine(copy.LocalRootPath, copy.Path.Value), copy.Categories, copy.Term.ToNullable());
}
