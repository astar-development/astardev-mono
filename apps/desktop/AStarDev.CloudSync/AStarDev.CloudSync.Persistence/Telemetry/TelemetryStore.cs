using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>
/// SQLite implementation of <see cref="ITelemetryStore"/> over <c>telemetry.db</c>. The file and its schema are created by the first call that reaches it;
/// a call that cannot open or migrate the file fails with <see cref="StorageFailed"/> and the next call tries again.
/// </summary>
internal sealed class TelemetryStore(IDbContextFactory<TelemetryDbContext> contextFactory) : ITelemetryStore
{
    private readonly SemaphoreSlim migration = new(1, 1);
    private volatile bool migrated;

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> AppendAsync(IReadOnlyList<TelemetryEntry> entries, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (entries.Count == 0) return new Ok<Unit, StoreError>(Unit.Instance);

        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await OpenAsync(token).ConfigureAwait(false);
            context.Entries.AddRange(entries.Select(ToEntity));
            await context.SaveChangesAsync(token).ConfigureAwait(false);

            return Unit.Instance;
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<TelemetryEntry>, StoreError>> QueryAsync(TelemetryQuery query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await OpenAsync(token).ConfigureAwait(false);
            var kind = (int)query.Kind;
            var since = query.Since.UtcTicks;
            var pattern = $"%{query.Text}%";
            var rows = await context.Entries.AsNoTracking()
                .Where(entity => entity.Kind == kind && entity.TimestampTicks >= since && entity.Level >= query.MinimumLevel && EF.Functions.Like(entity.Text, pattern))
                .OrderByDescending(entity => entity.TimestampTicks)
                .ThenByDescending(entity => entity.Id)
                .Take(Math.Max(query.Limit, 0))
                .ToListAsync(token).ConfigureAwait(false);

            return (IReadOnlyList<TelemetryEntry>)[.. rows.Select(ToEntry)];
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<int, StoreError>> PruneAsync(DateTimeOffset olderThan, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await OpenAsync(token).ConfigureAwait(false);
            var cutoff = olderThan.UtcTicks;

            var deleted = await context.Entries.Where(entity => entity.TimestampTicks < cutoff).ExecuteDeleteAsync(token).ConfigureAwait(false);
            if (deleted > 0) await ReclaimAsync(context, token).ConfigureAwait(false);

            return deleted;
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    // VACUUM rewrites the whole file, so it waits until more than a quarter of the pages are free; until then new entries reuse them.
    private static async Task ReclaimAsync(TelemetryDbContext context, CancellationToken cancellationToken)
    {
        var mostlyFree = await context.Database.SqlQueryRaw<bool>("SELECT free.freelist_count * 4 > total.page_count AS Value FROM pragma_freelist_count AS free, pragma_page_count AS total").ToListAsync(cancellationToken).ConfigureAwait(false);
        if (mostlyFree[0]) await context.Database.ExecuteSqlRawAsync("VACUUM", cancellationToken).ConfigureAwait(false);

        await context.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE)", cancellationToken).ConfigureAwait(false);
    }

    private static TelemetryEntryEntity ToEntity(TelemetryEntry entry)
        => new() { Kind = (int)entry.Kind, TimestampTicks = entry.Timestamp.UtcTicks, Level = entry.Level, Source = entry.Source, Text = entry.Text };

    private static TelemetryEntry ToEntry(TelemetryEntryEntity entity)
        => new((TelemetryKind)entity.Kind, new DateTimeOffset(entity.TimestampTicks, TimeSpan.Zero), entity.Level, entity.Source, entity.Text);

    private static StoreError ToStorageFailure(Exception exception) => new StorageFailed(exception.Message);

    private async Task<TelemetryDbContext> OpenAsync(CancellationToken cancellationToken)
    {
        await EnsureMigratedAsync(cancellationToken).ConfigureAwait(false);

        return await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task EnsureMigratedAsync(CancellationToken cancellationToken)
    {
        if (migrated) return;

        await migration.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (migrated) return;

            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            migrated = true;
        }
        finally
        {
            migration.Release();
        }
    }
}
