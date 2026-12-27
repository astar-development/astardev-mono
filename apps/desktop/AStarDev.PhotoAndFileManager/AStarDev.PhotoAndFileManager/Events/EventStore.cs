using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Events;

/// <summary>Whether a listed moment is one event or a trip of several.</summary>
internal enum MomentKind
{
    /// <summary>One event.</summary>
    Event,

    /// <summary>A trip: several events away from home.</summary>
    Trip
}

/// <summary>Which moments the events screen lists.</summary>
/// <param name="Year">Only moments that start in this year; none for every year.</param>
/// <param name="TripsOnly">Only trips.</param>
/// <param name="AccountId">Only moments with a photo in this account; none for every account.</param>
internal sealed record MomentFilter(int? Year = null, bool TripsOnly = false, Guid? AccountId = null);

/// <summary>An event or trip as the events screen lists it.</summary>
/// <param name="Kind">Event or trip.</param>
/// <param name="Id">The event's or trip's id.</param>
/// <param name="Name">The name the user gave it; none until they name it.</param>
/// <param name="Places">Where it was, from the offline place names; empty when unknown.</param>
/// <param name="Start">When its first photo was taken.</param>
/// <param name="End">When its last photo was taken.</param>
/// <param name="PhotoCount">How many photos it holds, copies counted once.</param>
/// <param name="Cover">The photo that stands for it; none when it cannot be read.</param>
internal sealed record Moment(MomentKind Kind, long Id, string? Name, string Places, DateTime Start, DateTime End, int PhotoCount, Photo? Cover);

/// <summary>
/// Reads events and trips for the events screen and keeps the user's corrections: names, covers, merges, splits and "not an event".
/// A merge, split or "not an event" pins the photos involved, so later runs of <see cref="EventFinder"/> leave them where the user put them.
/// </summary>
/// <param name="database">The photo index.</param>
internal sealed class EventStore(PhotoDatabase database)
{
    /// <summary>The events and trips that pass the filter, newest first.</summary>
    /// <returns>The moments; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<Moment>, string>> ListAsync(MomentFilter filter, CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<Moment>>(async (context, token) =>
        {
            var trips = context.Trips.AsNoTracking();
            if (filter.Year is { } year) trips = trips.Where(trip => trip.Start.Year == year);
            if (filter.AccountId is { } tripAccount)
            {
                trips = trips.Where(trip => context.Photos.Any(photo => photo.AccountId == tripAccount && context.Events.Any(photoEvent => photoEvent.Id == photo.EventId && photoEvent.TripId == trip.Id)));
            }

            var moments = (await trips.ToListAsync(token)).Select(trip => (Kind: MomentKind.Trip, trip.Id, trip.Name, trip.Places, trip.Start, trip.End, trip.PhotoCount, trip.CoverItemId)).ToList();
            if (!filter.TripsOnly)
            {
                var events = context.Events.AsNoTracking().Where(photoEvent => !photoEvent.NotAnEvent);
                if (filter.Year is { } eventYear) events = events.Where(photoEvent => photoEvent.Start.Year == eventYear);
                if (filter.AccountId is { } account) events = events.Where(photoEvent => context.Photos.Any(photo => photo.EventId == photoEvent.Id && photo.AccountId == account));

                var read = await events.ToListAsync(token);
                var ids = read.Select(photoEvent => photoEvent.Id).ToList();
                var places = (await context.Photos.AsNoTracking().Where(photo => photo.EventId != null && ids.Contains(photo.EventId.Value))
                        .Select(photo => new { photo.EventId, photo.Town, photo.Country }).ToListAsync(token))
                    .ToLookup(photo => photo.EventId!.Value, photo => (photo.Town, photo.Country));
                moments.AddRange(read.Select(photoEvent =>
                    (Kind: MomentKind.Event, photoEvent.Id, photoEvent.Name, TripNames.Places(places[photoEvent.Id]), photoEvent.Start, photoEvent.End, photoEvent.PhotoCount, photoEvent.CoverItemId)));
            }

            var covers = moments.Select(moment => moment.CoverItemId).OfType<Guid>().ToList();
            var photos = await context.Photos.AsNoTracking().Where(photo => covers.Contains(photo.ItemId)).ToDictionaryAsync(photo => photo.ItemId, token);

            return [.. moments.OrderByDescending(moment => moment.Start).ThenBy(moment => moment.Kind == MomentKind.Trip ? 0 : 1).ThenByDescending(moment => moment.Id)
                .Select(moment => new Moment(moment.Kind, moment.Id, moment.Name, moment.Places, moment.Start, moment.End, moment.PhotoCount,
                    moment.CoverItemId is { } cover ? photos.GetValueOrDefault(cover) : null))];
        }, cancellationToken);

    /// <summary>The years that have events, newest first.</summary>
    /// <returns>The years; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<int>, string>> YearsAsync(CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<int>>(async (context, token) =>
            await context.Events.Where(photoEvent => !photoEvent.NotAnEvent).Select(photoEvent => photoEvent.Start.Year).Distinct().OrderByDescending(year => year).ToListAsync(token), cancellationToken);

    /// <summary>The accounts that hold photos in the photo index, by name.</summary>
    /// <returns>The accounts; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<AccountOption>, string>> AccountsAsync(CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<AccountOption>>(async (context, token) =>
            (await context.Photos.Select(photo => new { photo.AccountId, photo.AccountName }).Distinct().ToListAsync(token))
            .Select(account => new AccountOption(account.AccountId, account.AccountName)).OrderBy(account => account.Name, StringComparer.CurrentCultureIgnoreCase).ToList(), cancellationToken);

    /// <summary>The photos of an event, or of every event of a trip, oldest first.</summary>
    /// <returns>The photos; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<Photo>, string>> PhotosAsync(MomentKind kind, long id, CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<Photo>>(async (context, token) =>
        {
            var photos = kind == MomentKind.Event
                ? context.Photos.Where(photo => photo.EventId == id)
                : context.Photos.Where(photo => context.Events.Any(photoEvent => photoEvent.Id == photo.EventId && photoEvent.TripId == id));

            return await photos.AsNoTracking().OrderBy(photo => photo.TimelineDate).ThenBy(photo => photo.ItemId).ToListAsync(token);
        }, cancellationToken);

    /// <summary>Names an event or trip; a blank name goes back to its places and dates.</summary>
    /// <returns><see cref="Unit"/>; or why it could not be saved.</returns>
    public Task<Result<Unit, string>> RenameAsync(MomentKind kind, long id, string name, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var named = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            _ = kind == MomentKind.Event
                ? await context.Events.Where(photoEvent => photoEvent.Id == id).ExecuteUpdateAsync(setters => setters.SetProperty(photoEvent => photoEvent.Name, named), token)
                : await context.Trips.Where(trip => trip.Id == id).ExecuteUpdateAsync(setters => setters.SetProperty(trip => trip.Name, named), token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>Makes a photo of the event its cover, kept by later runs while the photo stays in the event.</summary>
    /// <returns><see cref="Unit"/>; or why it could not be saved.</returns>
    public Task<Result<Unit, string>> SetCoverAsync(long eventId, Guid itemId, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            _ = await context.Events.Where(photoEvent => photoEvent.Id == eventId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(photoEvent => photoEvent.CoverItemId, itemId).SetProperty(photoEvent => photoEvent.CoverChosen, true), token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>Merges events into the earliest of them, keeping its name and id; their photos stay together from now on.</summary>
    /// <returns>The event they were merged into; or why it could not be saved.</returns>
    public Task<Result<long, string>> MergeAsync(IReadOnlyCollection<long> eventIds, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var target = await context.Events.Where(photoEvent => eventIds.Contains(photoEvent.Id)).OrderBy(photoEvent => photoEvent.Start).ThenBy(photoEvent => photoEvent.Id)
                .Select(photoEvent => photoEvent.Id).FirstAsync(token);
            await PinAsync(context, context.Photos.Where(photo => photo.EventId != null && eventIds.Contains(photo.EventId.Value)), target, token);

            return target;
        }, cancellationToken);

    /// <summary>Splits an event before a photo: that photo and every later one become a new event; both keep their photos from now on.</summary>
    /// <returns>The new event; the event itself when the photo is its first or not in it; or why it could not be saved.</returns>
    public Task<Result<long, string>> SplitAsync(long eventId, Guid atItemId, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var ordered = await context.Photos.Where(photo => photo.EventId == eventId).OrderBy(photo => photo.TimelineDate).ThenBy(photo => photo.ItemId)
                .Select(photo => new { photo.ItemId, photo.TimelineDate }).ToListAsync(token);
            var at = ordered.FindIndex(photo => photo.ItemId == atItemId);
            if (at <= 0) return eventId;

            var later = ordered.Skip(at).Select(photo => photo.ItemId).ToList();
            var earlier = ordered.Take(at).Select(photo => photo.ItemId).ToList();
            var split = context.Events.Add(new PhotoEvent { Start = ordered[at].TimelineDate!.Value, End = ordered[^1].TimelineDate!.Value }).Entity;
            _ = await context.SaveChangesAsync(token);
            await PinAsync(context, context.Photos.Where(photo => earlier.Contains(photo.ItemId)), eventId, token);
            await PinAsync(context, context.Photos.Where(photo => later.Contains(photo.ItemId)), split.Id, token);

            return split.Id;
        }, cancellationToken);

    /// <summary>Says an event's photos are not an event: it leaves the events screen and trips, and its photos stay out of other events.</summary>
    /// <returns><see cref="Unit"/>; or why it could not be saved.</returns>
    public Task<Result<Unit, string>> MarkNotAnEventAsync(long eventId, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            _ = await context.Events.Where(photoEvent => photoEvent.Id == eventId).ExecuteUpdateAsync(setters => setters.SetProperty(photoEvent => photoEvent.NotAnEvent, true), token);
            await PinAsync(context, context.Photos.Where(photo => photo.EventId == eventId), eventId, token);

            return Unit.Instance;
        }, cancellationToken);

    // Pinned photos stay in their event; clearing EventChecked has the event finder describe the events and work out the trips again.
    private static async Task PinAsync(PhotoIndexDbContext context, IQueryable<Photo> photos, long eventId, CancellationToken cancellationToken)
        => _ = await photos.ExecuteUpdateAsync(
            setters => setters.SetProperty(photo => photo.EventId, eventId).SetProperty(photo => photo.EventPinned, true).SetProperty(photo => photo.EventChecked, false), cancellationToken);
}
