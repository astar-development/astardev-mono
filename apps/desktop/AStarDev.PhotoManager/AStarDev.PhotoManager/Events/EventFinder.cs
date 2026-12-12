using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.Events;

/// <summary>What a run of the event finder did.</summary>
/// <param name="Events">How many events there are now.</param>
/// <param name="Grouped">How many photos are in one.</param>
/// <param name="FallbackDated">How many photos are left out because their date is only a fallback, such as the file's date.</param>
internal sealed record EventRun(int Events, int Grouped, int FallbackDated);

/// <summary>
/// Groups every photo with a timeline date into events (<see cref="EventGrouping"/>) in the background, across all accounts, while the metadata worker is idle.
/// It runs when a photo is new or its date changed, or photos were removed. Each run regroups the whole library, then keeps the id of every event
/// that keeps most of its photos, so a new photo joins or extends an event and the user's names and covers are never lost.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="rules">When one event ends and the next begins.</param>
/// <param name="metadata">The metadata worker; events wait until it is idle.</param>
/// <param name="time">Drives the idle interval.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
internal sealed class EventFinder(PhotoDatabase database, EventRules rules, PhotoStageWorker metadata, TimeProvider time, ILogger<EventFinder> logger) : BackgroundService
{
    /// <summary>Regroups the photos when something changed since the last run.</summary>
    /// <returns>What it did; none when nothing changed; or why it failed.</returns>
    public Task<Result<Option<EventRun>, string>> RunAsync(CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var changed = await context.Photos.AnyAsync(photo => !photo.EventChecked && photo.MetadataState != ProcessingState.Pending, token)
                || await context.Events.SumAsync(photoEvent => photoEvent.Members, token) != await context.Photos.CountAsync(photo => photo.EventId != null, token);
            if (!changed) return Option.None<EventRun>();

            var dated = await context.Photos.AsNoTracking().Where(photo => photo.TimelineDate != null)
                .Select(photo => new { photo.ItemId, photo.TimelineDate, photo.Latitude, photo.Longitude, photo.LocalHash, photo.EventId }).ToListAsync(token);
            var photos = dated.Select(photo => new EventPhoto(photo.ItemId, photo.TimelineDate!.Value, photo.Latitude, photo.Longitude, photo.LocalHash ?? photo.ItemId.ToString(), photo.EventId));
            var groups = EventGrouping.Group(photos, rules);
            var existing = await context.Events.ToDictionaryAsync(photoEvent => photoEvent.Id, token);
            var kept = Match(groups, existing.Keys);

            var entities = groups.Select((group, index) => kept.TryGetValue(index, out var id) ? existing[id] : context.Events.Add(new PhotoEvent()).Entity).ToList();
            foreach (var (photoEvent, group) in entities.Zip(groups)) Describe(photoEvent, group);
            foreach (var gone in existing.Values.Where(photoEvent => !kept.ContainsValue(photoEvent.Id))) _ = context.Events.Remove(gone);
            _ = await context.SaveChangesAsync(token);

            var assigned = entities.Zip(groups).SelectMany(pair => pair.Second.Select(photo => (photo.ItemId, pair.First.Id))).ToDictionary(pair => pair.ItemId, pair => pair.Id);
            await AssignAsync(context, assigned, dated.Where(photo => photo.EventId is not null && !assigned.ContainsKey(photo.ItemId)).Select(photo => photo.ItemId), token);
            _ = await context.Photos.Where(photo => photo.TimelineDate == null && photo.EventId != null).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.EventId, (long?)null), token);
            _ = await context.Photos.Where(photo => !photo.EventChecked && photo.MetadataState != ProcessingState.Pending)
                .ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.EventChecked, true), token);
            var fallback = await context.Photos.CountAsync(photo => photo.TimelineDate == null && photo.DateTaken != null, token);

            return Option.Some(new EventRun(groups.Count, assigned.Count, fallback));
        }, cancellationToken);

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                if (metadata.Status.State == PhotoWorkerState.Idle)
                {
                    switch (await RunAsync(stoppingToken))
                    {
                        case Ok<Option<EventRun>, string> { Value: Option<EventRun>.Some run }:
                            EventLog.Grouped(logger, run.Value.Events, run.Value.Grouped, run.Value.FallbackDated);
                            break;
                        case Fail<Option<EventRun>, string> failed:
                            EventLog.Failed(logger, failed.Error);
                            break;
                    }
                }

                await Task.Delay(PhotoStageWorker.IdleInterval, time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    // Each old event goes to the new group holding most of its photos, the biggest overlaps first; an event matches one group at most.
    private static Dictionary<int, long> Match(IReadOnlyList<IReadOnlyList<EventPhoto>> groups, IEnumerable<long> existing)
    {
        var known = existing.ToHashSet();
        var overlaps = groups.SelectMany((group, index) => group.Where(photo => photo.EventId is { } id && known.Contains(id))
                .GroupBy(photo => photo.EventId!.Value).Select(shared => (Index: index, EventId: shared.Key, Count: shared.Count())))
            .OrderByDescending(overlap => overlap.Count).ThenBy(overlap => overlap.Index);
        var kept = new Dictionary<int, long>();
        var used = new HashSet<long>();
        foreach (var overlap in overlaps)
        {
            if (kept.ContainsKey(overlap.Index) || !used.Add(overlap.EventId)) continue;

            kept[overlap.Index] = overlap.EventId;
        }

        return kept;
    }

    private static void Describe(PhotoEvent photoEvent, IReadOnlyList<EventPhoto> group)
    {
        (photoEvent.Start, photoEvent.End, photoEvent.Members) = (group[0].Taken, group[^1].Taken, group.Count);
        photoEvent.PhotoCount = group.Select(photo => photo.Copy).Distinct().Count();
        var located = group.Where(photo => photo is { Latitude: not null, Longitude: not null }).ToList();
        (photoEvent.Latitude, photoEvent.Longitude) = located.Count == 0 ? ((double?, double?))(null, null) : (located.Average(photo => photo.Latitude!.Value), located.Average(photo => photo.Longitude!.Value));
        if (!photoEvent.CoverChosen || group.All(photo => photo.ItemId != photoEvent.CoverItemId)) (photoEvent.CoverItemId, photoEvent.CoverChosen) = (group[group.Count / 2].ItemId, false);
    }

    private static async Task AssignAsync(PhotoIndexDbContext context, Dictionary<Guid, long> assigned, IEnumerable<Guid> leaving, CancellationToken cancellationToken)
    {
        foreach (var byEvent in assigned.GroupBy(pair => pair.Value))
        {
            foreach (var chunk in byEvent.Select(pair => pair.Key).Chunk(500))
            {
                _ = await context.Photos.Where(photo => chunk.Contains(photo.ItemId) && photo.EventId != byEvent.Key)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.EventId, byEvent.Key), cancellationToken);
            }
        }

        foreach (var chunk in leaving.Chunk(500))
        {
            _ = await context.Photos.Where(photo => chunk.Contains(photo.ItemId)).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.EventId, (long?)null), cancellationToken);
        }
    }
}
