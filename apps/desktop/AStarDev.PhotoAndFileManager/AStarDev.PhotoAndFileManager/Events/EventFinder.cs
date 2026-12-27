using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Events;

/// <summary>What a run of the event finder did.</summary>
/// <param name="Events">How many events there are now.</param>
/// <param name="Grouped">How many photos are in one.</param>
/// <param name="FallbackDated">How many photos are left out because their date is only a fallback, such as the file's date.</param>
/// <param name="Trips">How many trips there are now.</param>
internal sealed record EventRun(int Events, int Grouped, int FallbackDated, int Trips = 0);

/// <summary>
/// Groups every photo with a timeline date into events (<see cref="EventGrouping"/>) in the background, across all accounts, while the metadata worker is idle.
/// It runs when a photo is new or its date changed, or photos were removed. Each run regroups the whole library, then keeps the id of every event
/// that keeps most of its photos, so a new photo joins or extends an event and the user's names and covers are never lost.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="rules">When one event ends and the next begins.</param>
/// <param name="trips">How far from home, in kilometres, a trip must go.</param>
/// <param name="metadata">The metadata worker; events wait until it is idle.</param>
/// <param name="time">Drives the idle interval.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
internal sealed class EventFinder(PhotoDatabase database, EventRules rules, TripRules trips, PhotoStageWorker metadata, TimeProvider time, ILogger<EventFinder> logger) : BackgroundService
{
    /// <summary>The setting holding the home the last run used, so a new home works the trips out again.</summary>
    public const string HomeAppliedKey = "Trips:HomeApplied";

    /// <summary>Regroups the photos when something changed since the last run.</summary>
    /// <returns>What it did; none when nothing changed; or why it failed.</returns>
    public Task<Result<Option<EventRun>, string>> RunAsync(CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var home = await Setting(context, HomeSettings.Key, token);
            var changed = await context.Photos.AnyAsync(photo => !photo.EventChecked && photo.MetadataState != ProcessingState.Pending, token)
                || await context.Events.SumAsync(photoEvent => photoEvent.Members, token) != await context.Photos.CountAsync(photo => photo.EventId != null, token)
                || home != await Setting(context, HomeAppliedKey, token);
            if (!changed) return Option.None<EventRun>();

            var dated = await context.Photos.AsNoTracking().Where(photo => photo.TimelineDate != null)
                .Select(photo => new { photo.ItemId, photo.TimelineDate, photo.Latitude, photo.Longitude, photo.LocalHash, photo.EventId, photo.EventPinned }).ToListAsync(token);
            var existing = await context.Events.ToDictionaryAsync(photoEvent => photoEvent.Id, token);
            var photos = dated.Select(photo => (Photo: new EventPhoto(photo.ItemId, photo.TimelineDate!.Value, photo.Latitude, photo.Longitude, photo.LocalHash ?? photo.ItemId.ToString(), photo.EventId),
                Pinned: photo.EventPinned && photo.EventId is { } id && existing.ContainsKey(id))).ToList();

            // Photos the user placed by merging, splitting or marking not an event stay where they are; only the rest are grouped.
            var corrected = photos.Where(photo => photo.Pinned).GroupBy(photo => photo.Photo.EventId!.Value)
                .ToDictionary(group => group.Key, group => (IReadOnlyList<EventPhoto>)[.. group.Select(photo => photo.Photo).OrderBy(photo => photo.Taken).ThenBy(photo => photo.ItemId)]);
            var groups = EventGrouping.Group(photos.Where(photo => !photo.Pinned).Select(photo => photo.Photo), rules);
            var kept = Match(groups, existing.Keys.Where(id => !corrected.ContainsKey(id)));

            var entities = groups.Select((group, index) => kept.TryGetValue(index, out var id) ? existing[id] : context.Events.Add(new PhotoEvent()).Entity).ToList();
            foreach (var (photoEvent, group) in entities.Zip(groups)) Describe(photoEvent, group);
            foreach (var (id, group) in corrected) Describe(existing[id], group);
            foreach (var gone in existing.Values.Where(photoEvent => !kept.ContainsValue(photoEvent.Id) && !corrected.ContainsKey(photoEvent.Id))) _ = context.Events.Remove(gone);
            _ = await context.SaveChangesAsync(token);

            var assigned = entities.Zip(groups).SelectMany(pair => pair.Second.Select(photo => (photo.ItemId, pair.First.Id)))
                .Concat(corrected.SelectMany(pair => pair.Value.Select(photo => (photo.ItemId, Id: pair.Key)))).ToDictionary(pair => pair.ItemId, pair => pair.Id);
            entities.AddRange(corrected.Keys.Select(id => existing[id]));
            await AssignAsync(context, assigned, dated.Where(photo => photo.EventId is not null && !assigned.ContainsKey(photo.ItemId)).Select(photo => photo.ItemId), token);
            _ = await context.Photos.Where(photo => photo.TimelineDate == null && photo.EventId != null).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.EventId, (long?)null), token);
            _ = await context.Photos.Where(photo => !photo.EventChecked && photo.MetadataState != ProcessingState.Pending)
                .ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.EventChecked, true), token);
            var fallback = await context.Photos.CountAsync(photo => photo.TimelineDate == null && photo.DateTaken != null, token);
            var tripCount = await FindTripsAsync(context, entities, token);
            var applied = await context.Settings.FirstOrDefaultAsync(setting => setting.Key == HomeAppliedKey, token) ?? context.Settings.Add(new PhotoIndexSetting { Key = HomeAppliedKey }).Entity;
            applied.Value = home ?? string.Empty;
            _ = await context.SaveChangesAsync(token);

            return Option.Some(new EventRun(entities.Count(photoEvent => !photoEvent.NotAnEvent), assigned.Count, fallback, tripCount));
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

    private static async Task<string?> Setting(PhotoIndexDbContext context, string key, CancellationToken cancellationToken)
        => await context.Settings.AsNoTracking().Where(setting => setting.Key == key).Select(setting => setting.Value).FirstOrDefaultAsync(cancellationToken) is { Length: > 0 } value ? value : null;

    // Trips keep their ids the way events do: each old trip goes to the new trip holding most of its events.
    private async Task<int> FindTripsAsync(PhotoIndexDbContext context, IReadOnlyList<PhotoEvent> events, CancellationToken cancellationToken)
    {
        var home = await HomeSettings.InUseAsync(context, cancellationToken);
        var found = TripDetection.Find(
            events.Where(photoEvent => !photoEvent.NotAnEvent).OrderBy(photoEvent => photoEvent.Start).Select(photoEvent => new TripEvent(
                photoEvent.Id, photoEvent.Start, photoEvent.End, photoEvent is { Latitude: { } north, Longitude: { } east } ? new GeoPoint(north, east) : null, photoEvent.TripId)),
            home,
            trips.AwayKilometres);
        var existing = await context.Trips.ToDictionaryAsync(trip => trip.Id, cancellationToken);
        var kept = MatchTrips(found, existing.Keys);
        var entities = found.Select((trip, index) => kept.TryGetValue(index, out var id) ? existing[id] : context.Trips.Add(new PhotoTrip()).Entity).ToList();
        var eventIds = found.SelectMany(trip => trip.Select(photoEvent => photoEvent.Id)).ToList();
        var places = (await context.Photos.AsNoTracking().Where(photo => photo.EventId != null && eventIds.Contains(photo.EventId.Value))
                .Select(photo => new { photo.EventId, photo.Town, photo.Country }).ToListAsync(cancellationToken))
            .ToLookup(photo => photo.EventId!.Value, photo => (photo.Town, photo.Country));
        var byId = events.ToDictionary(photoEvent => photoEvent.Id);
        foreach (var (trip, members) in entities.Zip(found))
        {
            var memberEvents = members.Select(member => byId[member.Id]).ToList();
            (trip.Start, trip.End, trip.EventCount) = (members[0].Start, members[^1].End, members.Count);
            trip.PhotoCount = memberEvents.Sum(photoEvent => photoEvent.PhotoCount);
            trip.CoverItemId = memberEvents.MaxBy(photoEvent => photoEvent.PhotoCount)!.CoverItemId;
            trip.Places = TripNames.Places(members.SelectMany(member => places[member.Id]));
        }

        foreach (var gone in existing.Values.Where(trip => !kept.ContainsValue(trip.Id))) _ = context.Trips.Remove(gone);
        _ = await context.SaveChangesAsync(cancellationToken);

        var tripOf = entities.Zip(found).SelectMany(pair => pair.Second.Select(member => (member.Id, TripId: pair.First.Id))).ToDictionary(pair => pair.Id, pair => (long?)pair.TripId);
        foreach (var photoEvent in events) photoEvent.TripId = tripOf.GetValueOrDefault(photoEvent.Id);

        return found.Count;
    }

    private static Dictionary<int, long> MatchTrips(IReadOnlyList<IReadOnlyList<TripEvent>> found, IEnumerable<long> existing)
    {
        var known = existing.ToHashSet();
        var overlaps = found.SelectMany((trip, index) => trip.Where(member => member.TripId is { } id && known.Contains(id))
                .GroupBy(member => member.TripId!.Value).Select(shared => (Index: index, TripId: shared.Key, Count: shared.Count())))
            .OrderByDescending(overlap => overlap.Count).ThenBy(overlap => overlap.Index);
        var kept = new Dictionary<int, long>();
        var used = new HashSet<long>();
        foreach (var overlap in overlaps)
        {
            if (kept.ContainsKey(overlap.Index) || !used.Add(overlap.TripId)) continue;

            kept[overlap.Index] = overlap.TripId;
        }

        return kept;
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
