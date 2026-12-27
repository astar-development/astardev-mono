using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Places;

/// <summary>
/// Tags each photo with its country and town as terms of the <see cref="Category"/> category, so the search finds, say, "Spain" photos.
/// Only changes are stored: a photo is pending while its <see cref="Photo.Country"/> or <see cref="Photo.Town"/> differs from what it was last tagged with.
/// A place no longer true is removed when the new one is added; when the tags cannot be stored, the run stops and the next interval tries again.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="store">Stores the tags.</param>
/// <param name="ready">Holds the first run back until CloudSync's terms and tags are copied.</param>
/// <param name="interval">How long between runs.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="logger">Receives counts and failures, never paths or places.</param>
internal sealed class PlaceTagSender(
    PhotoDatabase database, ClassificationStore store, ClassificationReady ready, TimeSpan interval, TimeProvider time, ILogger<PlaceTagSender> logger) : BackgroundService
{
    /// <summary>The category for places.</summary>
    public const string Category = "Place";

    /// <summary>How many photos are tagged together.</summary>
    public const int BatchSize = 200;

    /// <summary>Stores every pending photo's place changes once.</summary>
    /// <returns>A task that completes when nothing is left to store or storing failed. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (await database.MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated)
        {
            PlaceTagLog.Failed(logger, notMigrated.Error);
            return;
        }

        var done = 0;
        var batch = await PendingAsync(null, cancellationToken);
        while (batch.Count > 0)
        {
            if (await StoreAsync(batch, cancellationToken) is Fail<Unit, ClassificationError> failed)
            {
                PlaceTagLog.Failed(logger, failed.Error.Reason.ToString());
                return;
            }

            await MarkStoredAsync(batch, cancellationToken);
            done += batch.Count;
            batch = await PendingAsync(batch[^1].ItemId, cancellationToken);
        }

        if (done > 0) PlaceTagLog.Stored(logger, done);
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval, time);
        try
        {
            await ready.WaitAsync(stoppingToken);
            do
            {
                await RunAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    private async Task<List<Pending>> PendingAsync(Guid? after, CancellationToken cancellationToken)
    {
        await using var context = database.CreateContext();
        var photos = context.Photos.AsNoTracking().Where(photo => photo.Country != photo.TaggedCountry || photo.Town != photo.TaggedTown);
        if (after is { } itemId) photos = photos.Where(photo => photo.ItemId.CompareTo(itemId) > 0);

        return await photos.OrderBy(photo => photo.ItemId).Take(BatchSize)
            .Select(photo => new Pending(photo.ItemId, photo.Town, photo.Country, photo.TaggedTown, photo.TaggedCountry)).ToListAsync(cancellationToken);
    }

    private Task<Result<Unit, ClassificationError>> StoreAsync(IReadOnlyList<Pending> batch, CancellationToken cancellationToken)
        => store.ChangeTagsAsync(
            [.. batch.Select(pending => new ItemTerms(pending.ItemId, [.. Tags(pending.TaggedCountry, pending.TaggedTown).Except(Tags(pending.Country, pending.Town))]))],
            [.. batch.Select(pending => new ItemTerms(pending.ItemId, [.. Tags(pending.Country, pending.Town).Except(Tags(pending.TaggedCountry, pending.TaggedTown))]))],
            cancellationToken);

    private static IEnumerable<(string Category, string Text)> Tags(string? country, string? town)
        => new[] { country, town }.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase).Select(name => (Category, name!));

    // Records what was stored, not the photo's current place: a change made meanwhile stays pending.
    private async Task MarkStoredAsync(IReadOnlyList<Pending> stored, CancellationToken cancellationToken)
    {
        var byItem = stored.ToDictionary(pending => pending.ItemId);
        var ids = byItem.Keys.ToList();
        await using var context = database.CreateContext();
        foreach (var photo in await context.Photos.Where(photo => ids.Contains(photo.ItemId)).ToListAsync(cancellationToken))
        {
            (photo.TaggedCountry, photo.TaggedTown) = (byItem[photo.ItemId].Country, byItem[photo.ItemId].Town);
        }

        _ = await context.SaveChangesAsync(cancellationToken);
    }

    private sealed record Pending(Guid ItemId, string? Town, string? Country, string? TaggedTown, string? TaggedCountry);
}
