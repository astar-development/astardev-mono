using System.Text.Json;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>SQLite implementation of <see cref="IItemIndexStore"/>. Each call uses its own short-lived context, so no tracked entity outlives a page and memory stays flat however many items are crawled.</summary>
internal sealed class ItemIndexStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IItemIndexStore
{
    /// <inheritdoc/>
    public async Task<Result<CrawlCheckpoint, StoreError>> GetCheckpointAsync(SyncScope scope, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var entity = await context.CrawlCheckpoints.AsNoTracking().SingleOrDefaultAsync(row => row.SyncJobId == scope.SyncJobId && row.RemoteRootId == scope.RemoteRootId, token).ConfigureAwait(false);

            if (entity is null) return CrawlCheckpoint.None;

            var state = await context.DeltaStates.AsNoTracking().SingleOrDefaultAsync(row => row.SyncJobId == scope.SyncJobId && row.RemoteRootId == scope.RemoteRootId, token).ConfigureAwait(false);

            return entity.ToCheckpoint(state?.DeltaToken);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> SavePageAsync(SyncScope scope, IReadOnlyList<ProviderItem> items, CrawlCheckpoint checkpoint, DateTimeOffset observedUtc, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Result<Unit, StoreError>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            if (!await context.SyncScopes.AnyAsync(row => row.SyncJobId == scope.SyncJobId && row.RemoteRootId == scope.RemoteRootId, token).ConfigureAwait(false)) return new Fail<Unit, StoreError>(new SyncScopeNotFound(scope));

            await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            await UpsertItemsAsync(context, scope.SyncJobId, items, observedUtc, token).ConfigureAwait(false);
            await UpsertCheckpointAsync(context, scope, checkpoint, observedUtc, token).ConfigureAwait(false);
            await context.SaveChangesAsync(token).ConfigureAwait(false);
            if (checkpoint.Completed) await LinkLateParentsAsync(context, scope.SyncJobId, token).ConfigureAwait(false);
            await transaction.CommitAsync(token).ConfigureAwait(false);

            return new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure).Bind(static result => result);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> ResetScopeAsync(SyncScope scope, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Result<Unit, StoreError>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            if (!await context.SyncScopes.AnyAsync(row => row.SyncJobId == scope.SyncJobId && row.RemoteRootId == scope.RemoteRootId, token).ConfigureAwait(false)) return new Fail<Unit, StoreError>(new SyncScopeNotFound(scope));

            await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            await context.CrawlCheckpoints.Where(row => row.SyncJobId == scope.SyncJobId && row.RemoteRootId == scope.RemoteRootId).ExecuteDeleteAsync(token).ConfigureAwait(false);
            await context.DeltaStates.Where(row => row.SyncJobId == scope.SyncJobId && row.RemoteRootId == scope.RemoteRootId).ExecuteDeleteAsync(token).ConfigureAwait(false);
            await transaction.CommitAsync(token).ConfigureAwait(false);

            return new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure).Bind(static result => result);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> ApplyDeltaPageAsync(SyncScope scope, IReadOnlyList<ProviderChange> changes, DeltaToken? newToken, DateTimeOffset observedUtc, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Result<Unit, StoreError>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            if (!await context.SyncScopes.AnyAsync(row => row.SyncJobId == scope.SyncJobId && row.RemoteRootId == scope.RemoteRootId, token).ConfigureAwait(false)) return new Fail<Unit, StoreError>(new SyncScopeNotFound(scope));

            await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            context.WritesNoPlanInput = changes.Count == 0;
            var files = ReportedFiles(changes);
            if (scope.IsFile && await AnyAwaitsFolderMoveAsync(context, scope.SyncJobId, files, token).ConfigureAwait(false)) return new Ok<Unit, StoreError>(Unit.Instance);

            var followed = await FollowReplacedFileAsync(context, scope, files, token).ConfigureAwait(false);
            await MoveFoldersAsync(context, scope.SyncJobId, changes, token).ConfigureAwait(false);
            await MoveSelectedFilesAsync(context, scope.SyncJobId, files, token).ConfigureAwait(false);
            var doomed = await ApplyChangesAsync(context, scope.SyncJobId, changes, observedUtc, token).ConfigureAwait(false);
            if (newToken is { } fresh) await UpsertDeltaStateAsync(context, followed, fresh, observedUtc, token).ConfigureAwait(false);
            await context.SaveChangesAsync(token).ConfigureAwait(false);
            if (newToken is not null) await LinkLateParentsAsync(context, scope.SyncJobId, token).ConfigureAwait(false);
            await DeleteItemsAsync(context, doomed, token).ConfigureAwait(false);
            await transaction.CommitAsync(token).ConfigureAwait(false);

            return new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure).Bind(static result => result);
    }

    private static async Task<Dictionary<RemoteItemId, ItemEntity>> LoadKnownAsync(CloudSyncDbContext context, SyncJobId jobId, IEnumerable<RemoteItemId> ids, CancellationToken cancellationToken)
    {
        var remoteIds = ids.Distinct().ToList();

        return (await context.Items.Where(row => row.SyncJobId == jobId && EF.Parameter(remoteIds).Contains(row.RemoteItemId)).ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(row => row.RemoteItemId)
            .ToDictionary(group => group.Key, group => group.First());
    }

    private static async Task UpsertItemsAsync(CloudSyncDbContext context, SyncJobId jobId, IReadOnlyList<ProviderItem> items, DateTimeOffset observedUtc, CancellationToken cancellationToken)
    {
        var known = await LoadKnownAsync(context, jobId, WithParents(items), cancellationToken).ConfigureAwait(false);
        var snapshots = await RemoteSnapshotsAsync(context, known, cancellationToken).ConfigureAwait(false);

        var batch = new IndexBatch<RemoteItemId>(context, jobId, known, snapshots, observedUtc);

        foreach (var item in items) Upsert(batch, item);
        foreach (var item in items) Link(known, item);
    }

    private static IEnumerable<RemoteItemId> WithParents(IEnumerable<ProviderItem> items)
        => items.SelectMany(item => item.ParentRemoteItemId.Match(parent => new[] { item.RemoteItemId, parent }, () => [item.RemoteItemId]));

    /// <summary>Points the item's row at the row of the folder the provider reports it in, or at none when that folder is not indexed for the job, so a stale link never makes a later folder delete remove a moved item. The id of a folder not indexed yet is kept for
    /// <see cref="LinkLateParentsAsync"/>.</summary>
    private static void Link(Dictionary<RemoteItemId, ItemEntity> known, ProviderItem item)
    {
        if (!known.TryGetValue(item.RemoteItemId, out var row)) return;

        var parent = item.ParentRemoteItemId.ToNullable();
        var folder = parent is { } reported ? known.GetValueOrDefault(reported) : null;
        row.ParentItemId = folder?.Id;
        row.UnlinkedParentRemoteItemId = folder is null ? parent : null;
    }

    /// <summary>Links the rows whose parent folder was listed on a later page than they were, by id only; a row whose parent is still not stored stays unlinked.</summary>
    private static Task LinkLateParentsAsync(CloudSyncDbContext context, SyncJobId jobId, CancellationToken cancellationToken)
    {
        var job = BulkSql.Text(jobId.Value);

        return context.Database.ExecuteSqlAsync($"""
            UPDATE Items SET ParentItemId = (SELECT parent.Id FROM Items AS parent WHERE parent.SyncJobId = Items.SyncJobId AND parent.RemoteItemId = Items.UnlinkedParentRemoteItemId LIMIT 1), UnlinkedParentRemoteItemId = NULL
            WHERE SyncJobId = {job} AND UnlinkedParentRemoteItemId IS NOT NULL AND EXISTS (SELECT 1 FROM Items AS parent WHERE parent.SyncJobId = Items.SyncJobId AND parent.RemoteItemId = Items.UnlinkedParentRemoteItemId)
            """, cancellationToken);
    }

    private static Task<Dictionary<ItemId, ItemSnapshotEntity>> RemoteSnapshotsAsync(CloudSyncDbContext context, Dictionary<RemoteItemId, ItemEntity> known, CancellationToken cancellationToken)
        => ItemSnapshotRows.LoadAsync(context, [.. known.Values.Select(item => item.Id)], SnapshotSource.Remote, cancellationToken);

    private static void Upsert(IndexBatch<RemoteItemId> batch, ProviderItem item)
    {
        var (context, jobId, known, snapshots, observedUtc) = batch;
        if (known.TryGetValue(item.RemoteItemId, out var existing))
        {
            existing.LocalPath = item.Path;
            existing.UpdatedUtc = observedUtc;
        }
        else
        {
            existing = new ItemEntity { Id = new ItemId(Guid.NewGuid()), SyncJobId = jobId, ItemType = item.ItemType, RemoteItemId = item.RemoteItemId, LocalPath = item.Path, CreatedUtc = observedUtc, UpdatedUtc = observedUtc };
            known[item.RemoteItemId] = existing;
            context.Items.Add(existing);
        }

        ItemSnapshotRows.Observe(context, snapshots, existing, SnapshotSource.Remote, new SnapshotObservation(item.Size, item.ModifiedUtc, item.ContentHash, Option.None<string>(), observedUtc));
    }

    /// <summary>Rewrites the paths of every renamed or moved folder, of the rows linked below it and of their baselines, records the local move still owed, and moves the paths of the job's selected and excluded folders at or below it along. Shallowest first, so a child renamed with its parent is
    /// moved from where the parent's move leaves it.</summary>
    /// <remarks>Only rows linked by parent id are rewritten here, never paths; <see cref="IFolderMoveStore.CompleteAsync"/> moves along what is on disk under the old folder once the disk has moved.</remarks>
    private static async Task MoveFoldersAsync(CloudSyncDbContext context, SyncJobId jobId, IReadOnlyList<ProviderChange> changes, CancellationToken cancellationToken)
    {
        var reported = new Dictionary<RemoteItemId, RelativePath>();
        foreach (var item in changes.Where(change => change.Kind != ChangeKind.Deleted).Select(change => change.Item).OfType<ProviderItem>().Where(item => item.ItemType == ItemType.Folder))
            reported[item.RemoteItemId] = item.Path;

        if (reported.Count == 0) return;

        var ids = reported.Keys.ToList();
        var stored = await context.Items.AsNoTracking().Where(row => row.SyncJobId == jobId && row.ItemType == ItemType.Folder && EF.Parameter(ids).Contains(row.RemoteItemId)).ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var folder in stored.Where(folder => folder.LocalPath != reported[folder.RemoteItemId]).OrderBy(folder => folder.LocalPath.Value.Count(character => character == '/')))
        {
            // Read again: moving a folder above this one has already rewritten its path.
            var from = await context.Items.Where(row => row.Id == folder.Id).Select(row => row.LocalPath).SingleAsync(cancellationToken).ConfigureAwait(false);
            var to = reported[folder.RemoteItemId];
            if (from != to) await MoveFolderAsync(context, jobId, folder.Id, FolderPathRewrite.Of(from, to), cancellationToken).ConfigureAwait(false);
        }
    }

    private static List<ProviderItem> ReportedFiles(IReadOnlyList<ProviderChange> changes)
        => [.. changes.Where(change => change.Kind != ChangeKind.Deleted).Select(change => change.Item).OfType<ProviderItem>().Where(item => item.ItemType == ItemType.File)];

    /// <summary>Points a single-file scope at the file that replaced it at its path, so a file deleted and created again is still followed. Any other scope is returned as it is.</summary>
    private static async Task<SyncScope> FollowReplacedFileAsync(CloudSyncDbContext context, SyncScope scope, List<ProviderItem> files, CancellationToken cancellationToken)
    {
        if (!scope.IsFile || files is not [var file] || file.RemoteItemId == scope.RemoteRootId) return scope;

        var job = BulkSql.Text(scope.SyncJobId.Value);
        var old = scope.RemoteRootId.Value;
        var current = file.RemoteItemId.Value;
        await context.Database.ExecuteSqlAsync($"""
            INSERT OR IGNORE INTO SyncScopes (SyncJobId, RemoteRootId, Path, IsExcluded, IsFile) SELECT SyncJobId, {current}, Path, IsExcluded, IsFile FROM SyncScopes WHERE SyncJobId = {job} AND RemoteRootId = {old};
            UPDATE OR IGNORE CrawlCheckpoints SET RemoteRootId = {current} WHERE SyncJobId = {job} AND RemoteRootId = {old};
            UPDATE OR IGNORE DeltaStates SET RemoteRootId = {current} WHERE SyncJobId = {job} AND RemoteRootId = {old};
            DELETE FROM SyncScopes WHERE SyncJobId = {job} AND RemoteRootId = {old};
            """, cancellationToken).ConfigureAwait(false);

        return scope with { RemoteRootId = file.RemoteItemId };
    }

    /// <summary>Moves the scope, item, baseline and local file of every single-file scope reported at a new path, the way a renamed folder is moved: nothing else would look at the new path, so the file would silently leave its scope.</summary>
    private static async Task MoveSelectedFilesAsync(CloudSyncDbContext context, SyncJobId jobId, List<ProviderItem> files, CancellationToken cancellationToken)
    {
        if (files.Count == 0) return;

        var ids = files.Select(file => file.RemoteItemId).Distinct().ToList();
        var selected = await context.SyncScopes.AsNoTracking().Where(row => row.SyncJobId == jobId && row.IsFile && EF.Parameter(ids).Contains(row.RemoteRootId)).ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var scope in selected)
        {
            var file = files.Last(item => item.RemoteItemId == scope.RemoteRootId);
            if (scope.Path == file.Path || await AwaitsFolderMoveAsync(context, jobId, file, cancellationToken).ConfigureAwait(false)) continue;

            var itemId = await context.Items.Where(row => row.SyncJobId == jobId && row.RemoteItemId == file.RemoteItemId).Select(row => row.Id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            await MoveFolderAsync(context, jobId, itemId, FolderPathRewrite.Of(scope.Path, file.Path), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<bool> AnyAwaitsFolderMoveAsync(CloudSyncDbContext context, SyncJobId jobId, List<ProviderItem> files, CancellationToken cancellationToken)
    {
        foreach (var file in files)
        {
            if (await AwaitsFolderMoveAsync(context, jobId, file, cancellationToken).ConfigureAwait(false)) return true;
        }

        return false;
    }

    /// <summary>Tells whether a file is at a new path only because a folder above it moved, and a folder scope has yet to report that move. Moving the file first would occupy the folder's target and block the folder's own move for good.</summary>
    private static async Task<bool> AwaitsFolderMoveAsync(CloudSyncDbContext context, SyncJobId jobId, ProviderItem file, CancellationToken cancellationToken)
    {
        if (file.ParentRemoteItemId.ToNullable() is not { } parentId) return false;

        var parents = await context.Items.Where(row => row.SyncJobId == jobId && row.ItemType == ItemType.Folder && row.RemoteItemId == parentId).Select(row => row.LocalPath).Take(1).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (parents is not [var indexed] || file.Path.Value == $"{indexed.Value}/{file.Path.Value[(file.Path.Value.LastIndexOf('/') + 1)..]}") return false;

        // An excluded folder below a selected one is still reported by the selected one, so only included scopes count.
        var folders = await context.SyncScopes.AsNoTracking().Where(row => row.SyncJobId == jobId && !row.IsFile && !row.IsExcluded).ToListAsync(cancellationToken).ConfigureAwait(false);

        return ScopeCoverage.Covers([.. folders.Select(row => row.ToScope())], indexed);
    }

    private static Task MoveFolderAsync(CloudSyncDbContext context, SyncJobId jobId, ItemId folderId, FolderPathRewrite rewrite, CancellationToken cancellationToken)
    {
        var job = BulkSql.Text(jobId.Value);
        var folder = BulkSql.Text(folderId.Value);

        return context.Database.ExecuteSqlAsync($"""
            INSERT INTO PendingFolderMoves (SyncJobId, FromPath, ToPath) VALUES ({job}, {rewrite.From}, {rewrite.To});
            UPDATE SyncScopes SET Path = {rewrite.To} || substr(Path, {rewrite.Suffix}) WHERE SyncJobId = {job} AND (Path = {rewrite.From} OR (Path >= {rewrite.Below} AND Path < {rewrite.Past}));
            WITH RECURSIVE subtree(Id) AS (SELECT {folder} UNION SELECT Items.Id FROM Items JOIN subtree ON Items.ParentItemId = subtree.Id)
            UPDATE KnownSnapshots SET Path = {rewrite.To} || substr(Path, {rewrite.Suffix}) WHERE ItemId IN (SELECT Id FROM subtree) AND (Path = {rewrite.From} OR (Path >= {rewrite.Below} AND Path < {rewrite.Past}));
            WITH RECURSIVE subtree(Id) AS (SELECT {folder} UNION SELECT Items.Id FROM Items JOIN subtree ON Items.ParentItemId = subtree.Id)
            UPDATE Items SET LocalPath = {rewrite.To} || substr(LocalPath, {rewrite.Suffix}) WHERE Id IN (SELECT Id FROM subtree) AND (LocalPath = {rewrite.From} OR (LocalPath >= {rewrite.Below} AND LocalPath < {rewrite.Past}));
            """, cancellationToken);
    }

    private static async Task<HashSet<ItemId>> ApplyChangesAsync(CloudSyncDbContext context, SyncJobId jobId, IReadOnlyList<ProviderChange> changes, DateTimeOffset observedUtc, CancellationToken cancellationToken)
    {
        var reported = changes.Where(change => change.Kind != ChangeKind.Deleted).Select(change => change.Item).OfType<ProviderItem>().ToList();
        var known = await LoadKnownAsync(context, jobId, changes.Select(change => change.RemoteItemId).Concat(WithParents(reported)), cancellationToken).ConfigureAwait(false);
        var snapshots = await RemoteSnapshotsAsync(context, known, cancellationToken).ConfigureAwait(false);
        var doomed = new HashSet<ItemId>();
        var batch = new IndexBatch<RemoteItemId>(context, jobId, known, snapshots, observedUtc);

        foreach (var change in changes)
        {
            switch (change.Kind)
            {
                case ChangeKind.Created:
                case ChangeKind.Modified:
                    if (change.Item is { } changed) Upsert(batch, changed);
                    break;
                case ChangeKind.Renamed:
                    if (change.Item is not { } renamed) break;
                    if (known.TryGetValue(renamed.RemoteItemId, out var existing))
                    {
                        existing.LocalPath = renamed.Path;
                        existing.UpdatedUtc = observedUtc;
                    }
                    else Upsert(batch, renamed);
                    break;
                case ChangeKind.Deleted:
                    if (known.Remove(change.RemoteItemId, out var gone)) Forget(context, snapshots, doomed, gone);
                    break;
            }
        }

        foreach (var item in reported) Link(known, item);

        return doomed;
    }

    private static void Forget(CloudSyncDbContext context, Dictionary<ItemId, ItemSnapshotEntity> snapshots, HashSet<ItemId> doomed, ItemEntity gone)
    {
        doomed.Add(gone.Id);
        context.Entry(gone).State = EntityState.Detached;
        if (snapshots.Remove(gone.Id, out var snapshot)) context.Entry(snapshot).State = EntityState.Detached;
    }

    /// <summary>Forgets the remote side of the items a delta page reported as deleted, and of every row still linked below them, with set-based statements after the page's other writes.</summary>
    /// <remarks>Only rows linked by parent id are followed, never paths, which go stale when a folder is renamed; an unlinked row is kept. A file whose <c>Local</c> snapshot says it is on disk stays as a local-only row (no remote id, parent link or <c>Remote</c> snapshot), because a remote delete
    /// raises no local event and nothing would observe the file again before planning; every other row is deleted, and the path of each deleted folder is recorded for <see cref="IRemovedFolderStore"/>. Baselines are not touched, so the planner still decides each file's local delete or conflict.
    /// Links inside the set are cleared first because the self-referencing restrict key is checked row by row.</remarks>
    private static async Task DeleteItemsAsync(CloudSyncDbContext context, HashSet<ItemId> doomed, CancellationToken cancellationToken)
    {
        if (doomed.Count == 0) return;

        var descendants = await UnlinkDescendantsAsync(context, doomed, cancellationToken).ConfigureAwait(false);
        var ids = StoredIds(doomed.Concat(descendants));
        var file = nameof(ItemType.File);
        var remote = nameof(SnapshotSource.Remote);
        var folder = nameof(ItemType.Folder);
        await context.Database.ExecuteSqlAsync($"""
            INSERT OR IGNORE INTO RemovedFolders (SyncJobId, Path) SELECT SyncJobId, LocalPath FROM Items WHERE ItemType = {folder} AND Id IN (SELECT value FROM json_each({ids}));
            DELETE FROM ItemSnapshots WHERE SnapshotSource = {remote} AND ItemId IN (SELECT value FROM json_each({ids}));
            DELETE FROM Items WHERE Id IN (SELECT value FROM json_each({ids})) AND NOT (ItemType = {file} AND IsOnDisk);
            UPDATE Items SET RemoteItemId = '', ParentItemId = NULL, UnlinkedParentRemoteItemId = NULL WHERE Id IN (SELECT value FROM json_each({ids}));
            """, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Clears the parent link of every row linked below the given rows, at any depth, and returns those rows.</summary>
    private static async Task<List<ItemId>> UnlinkDescendantsAsync(CloudSyncDbContext context, HashSet<ItemId> roots, CancellationToken cancellationToken)
    {
        var ids = StoredIds(roots);
        var unlinked = await context.Database.SqlQuery<string>(
            $"WITH RECURSIVE subtree(Id) AS (SELECT value FROM json_each({ids}) UNION SELECT Items.Id FROM Items JOIN subtree ON Items.ParentItemId = subtree.Id) UPDATE Items SET ParentItemId = NULL WHERE ParentItemId IN (SELECT Id FROM subtree) RETURNING Id AS Value")
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. unlinked.Select(text => new ItemId(Guid.Parse(text)))];
    }

    private static string StoredIds(IEnumerable<ItemId> ids) => JsonSerializer.Serialize(ids.Select(id => BulkSql.Text(id.Value)));

    private static async Task UpsertDeltaStateAsync(CloudSyncDbContext context, SyncScope scope, DeltaToken token, DateTimeOffset observedUtc, CancellationToken cancellationToken)
    {
        var row = await context.DeltaStates.SingleOrDefaultAsync(entity => entity.SyncJobId == scope.SyncJobId && entity.RemoteRootId == scope.RemoteRootId, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            row = new DeltaStateEntity { SyncJobId = scope.SyncJobId, RemoteRootId = scope.RemoteRootId };
            context.DeltaStates.Add(row);
        }

        row.DeltaToken = token;
        row.UpdatedUtc = observedUtc;
        await UpsertProviderStateAsync(context, scope.SyncJobId, token, observedUtc, cancellationToken).ConfigureAwait(false);
    }

    private static async Task UpsertProviderStateAsync(CloudSyncDbContext context, SyncJobId syncJobId, DeltaToken token, DateTimeOffset observedUtc, CancellationToken cancellationToken)
    {
        var state = await context.ProviderStates.SingleOrDefaultAsync(entity => entity.SyncJobId == syncJobId, cancellationToken).ConfigureAwait(false);
        if (state is null)
        {
            state = new ProviderStateEntity { SyncJobId = syncJobId };
            context.ProviderStates.Add(state);
        }

        state.DeltaToken = token;
        state.LastSyncUtc = observedUtc;
        state.LastScanUtc = observedUtc;
    }

    private static async Task UpsertCheckpointAsync(CloudSyncDbContext context, SyncScope scope, CrawlCheckpoint checkpoint, DateTimeOffset observedUtc, CancellationToken cancellationToken)
    {
        var row = await context.CrawlCheckpoints.SingleOrDefaultAsync(entity => entity.SyncJobId == scope.SyncJobId && entity.RemoteRootId == scope.RemoteRootId, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            row = new CrawlCheckpointEntity { SyncJobId = scope.SyncJobId, RemoteRootId = scope.RemoteRootId };
            context.CrawlCheckpoints.Add(row);
        }

        row.ResumeToken = checkpoint.ResumeToken;
        row.ItemsIndexed = checkpoint.ItemsIndexed;
        row.Completed = checkpoint.Completed;
        row.UpdatedUtc = observedUtc;
        if (checkpoint.DeltaToken is { } token) await UpsertDeltaStateAsync(context, scope, token, observedUtc, cancellationToken).ConfigureAwait(false);
    }

    private static StoreError ToStorageFailure(Exception exception) => new StorageFailed(exception.Message);
}
