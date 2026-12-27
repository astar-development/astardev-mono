using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Timeline;

/// <summary>How finely the timeline groups photos.</summary>
internal enum TimelineLevel
{
    /// <summary>One bucket per year.</summary>
    Year,

    /// <summary>One bucket per month.</summary>
    Month,

    /// <summary>One bucket per day.</summary>
    Day
}

/// <summary>The filters the timeline shares with the other photo screens.</summary>
/// <param name="AccountId">Only photos in this account; <see langword="null"/> for every account.</param>
/// <param name="FavouritesOnly">Only starred photos.</param>
/// <param name="HideNeverShown">Leave out photos marked never to be shown.</param>
/// <param name="Place">
/// Only photos taken in this town, region or country, ignoring the case of A to Z; <see langword="null"/> or blank for anywhere.
/// shortcut: SQLite's NOCASE folds only A to Z, so <c>ÎLE-DE-FRANCE</c> misses <c>Île-de-France</c>; fold in .NET if users type names in capitals.
/// </param>
internal sealed record TimelineFilter(Guid? AccountId = null, bool FavouritesOnly = false, bool HideNeverShown = false, string? Place = null);

/// <summary>The photos taken in one year, month or day.</summary>
/// <param name="Start">The first day of the bucket.</param>
/// <param name="Count">How many photos were taken in it.</param>
/// <param name="CoverItemId">CloudSync's item id of the newest photo in it.</param>
internal sealed record TimelineBucket(DateOnly Start, int Count, Guid CoverItemId);

/// <summary>A span of time on the camera's clock; either end may be open.</summary>
/// <param name="From">The earliest time taken, inclusive; <see langword="null"/> for no limit.</param>
/// <param name="Before">The time taken the photos come before, exclusive; <see langword="null"/> for no limit.</param>
internal sealed record TimelineRange(DateTime? From = null, DateTime? Before = null);

/// <summary>Where a page of the timeline carries on: after this photo, newest first.</summary>
/// <param name="Taken">The photo's <see cref="Photo.TimelineDate"/>.</param>
/// <param name="ItemId">The photo's item id, which breaks ties.</param>
internal sealed record TimelineCursor(DateTime Taken, Guid ItemId)
{
    /// <summary>The cursor after a photo that is on the timeline.</summary>
    /// <param name="photo">The last photo of a page.</param>
    public static TimelineCursor After(Photo photo) => new(photo.TimelineDate ?? throw new ArgumentException("The photo is not on the timeline.", nameof(photo)), photo.ItemId);
}

/// <summary>A photo on the timeline with what the user said about it.</summary>
/// <param name="Photo">The photo's row in the photo index.</param>
/// <param name="Mark">Its favourite and never-show marks; <see langword="null"/> when it has none.</param>
internal sealed record TimelinePhoto(Photo Photo, PhotoMark? Mark);

/// <summary>
/// Counts and pages the photo index by when each photo was taken (<see cref="Photo.TimelineDate"/>): the date the user set, or else the date the camera recorded,
/// as wall-clock time, so a photo stays on the day it was taken wherever that was. A photo with only a fallback date, one dated before 1990 or after today,
/// and one not read yet is not on the timeline: it is undated.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="clock">Says what today is.</param>
internal sealed class PhotoTimeline(PhotoDatabase database, TimeProvider clock)
{
    /// <summary>Counts the photos per year, month or day, newest first.</summary>
    /// <param name="level">How finely to group them.</param>
    /// <param name="filter">Which photos count.</param>
    /// <returns>The buckets that hold photos; or why they could not be read.</returns>
    public Task<Result<IReadOnlyList<TimelineBucket>, string>> BucketsAsync(TimelineLevel level, TimelineFilter filter, CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<TimelineBucket>>(async (context, token) =>
        {
            // TimelineDate is stored as "yyyy-MM-dd HH:mm:ss", so its first 4, 7 or 10 characters name the year, month or day.
            // SQLite takes the bare ItemId from the row that holds MAX(TimelineDate): the newest photo in the bucket.
            var length = level switch { TimelineLevel.Year => 4, TimelineLevel.Month => 7, _ => 10 };
            var (where, parameters) = Where(filter, Tomorrow());
            // Only constants and placeholders go into the text; the account goes in as a parameter.
            var sql = $"SELECT substr(p.TimelineDate, 1, {length}) AS Bucket, COUNT(*) AS Count, MAX(p.TimelineDate) AS Newest, p.ItemId AS CoverItemId FROM Photos p {where} GROUP BY Bucket ORDER BY Bucket DESC";
            var rows = await context.Database.SqlQueryRaw<BucketRow>(sql, parameters).ToListAsync(token);

            return rows.ConvertAll(row => new TimelineBucket(Start(row.Bucket), row.Count, row.CoverItemId));
        }, cancellationToken);

    /// <summary>Counts the photos that are not on the timeline (see <see cref="UndatedPageAsync"/>).</summary>
    /// <param name="filter">Which photos count.</param>
    /// <returns>How many; or why they could not be counted.</returns>
    public Task<Result<int, string>> UndatedCountAsync(TimelineFilter filter, CancellationToken cancellationToken)
        => database.ReadAsync((context, token) => Undated(Filtered(context, filter)).CountAsync(token), cancellationToken);

    /// <summary>Reads one page of the photos that are not on the timeline: those with only a fallback date, dated before 1990 or after today, or not read yet.</summary>
    /// <param name="after">Carry on after the photo with this item id; <see langword="null"/> for the first page.</param>
    /// <param name="take">How many photos a page holds at most.</param>
    /// <param name="filter">Which photos to list.</param>
    /// <returns>The photos by item id, with their marks; or why they could not be read.</returns>
    public Task<Result<IReadOnlyList<TimelinePhoto>, string>> UndatedPageAsync(Guid? after, int take, TimelineFilter filter, CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<TimelinePhoto>>(async (context, token) =>
        {
            var photos = Undated(Filtered(context, filter));
            if (after is { } itemId) photos = photos.Where(photo => photo.ItemId.CompareTo(itemId) > 0);

            return await WithMarksAsync(context, await photos.OrderBy(photo => photo.ItemId).Take(take).ToListAsync(token), token);
        }, cancellationToken);

    /// <summary>Sets or clears the date taken of photos whose own date is missing or wrong. The files are not changed.</summary>
    /// <param name="dates">Each photo's item id and its date as local wall-clock time; <see langword="null"/> to clear the date set before.</param>
    /// <returns><see cref="Unit"/>; or why the dates could not be stored.</returns>
    public Task<Result<Unit, string>> SetDatesAsync(IReadOnlyDictionary<Guid, DateTime?> dates, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var ids = dates.Keys.ToList();
            foreach (var photo in await context.Photos.Where(photo => ids.Contains(photo.ItemId)).ToListAsync(token)) (photo.DateOverride, photo.EventChecked) = (dates[photo.ItemId], false);
            _ = await context.SaveChangesAsync(token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>What to call events in day headers: the event's own name, else its trip's name or places; events with neither, or marked not an event, are left out.</summary>
    /// <param name="eventIds">The events.</param>
    /// <returns>The names by event id; or why they could not be read.</returns>
    public Task<Result<IReadOnlyDictionary<long, string>, string>> EventNamesAsync(IReadOnlyCollection<long> eventIds, CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyDictionary<long, string>>(async (context, token) =>
        {
            var rows = await (from photoEvent in context.Events.AsNoTracking()
                              where eventIds.Contains(photoEvent.Id) && !photoEvent.NotAnEvent
                              join trip in context.Trips on photoEvent.TripId equals trip.Id into trips
                              from trip in trips.DefaultIfEmpty()
                              select new { photoEvent.Id, photoEvent.Name, TripName = trip == null ? null : trip.Name, Places = trip == null ? null : trip.Places }).ToListAsync(token);

            return rows.Select(row => (row.Id, Name: row.Name ?? row.TripName ?? (string.IsNullOrEmpty(row.Places) ? null : row.Places)))
                .Where(row => row.Name is not null).ToDictionary(row => row.Id, row => row.Name!);
        }, cancellationToken);

    /// <summary>Lists every town, region and country a photo was taken in, once each, for the place filter.</summary>
    /// <returns>The names in alphabetical order; or why they could not be read.</returns>
    public Task<Result<IReadOnlyList<string>, string>> PlacesAsync(CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<string>>(async (context, token) =>
        {
            var photos = context.Photos.AsNoTracking();
            var names = await photos.Select(photo => photo.Town).Union(photos.Select(photo => photo.Region)).Union(photos.Select(photo => photo.Country)).ToListAsync(token);

            return [.. names.OfType<string>().Where(name => name.Length > 0).Order(StringComparer.InvariantCulture)];
        }, cancellationToken);

    /// <summary>Reads one page of the photos taken in a range, newest first with the item id breaking ties.</summary>
    /// <param name="range">When they were taken.</param>
    /// <param name="after">Carry on after this photo; <see langword="null"/> for the first page.</param>
    /// <param name="take">How many photos a page holds at most.</param>
    /// <param name="filter">Which photos to list.</param>
    /// <returns>The photos with their marks; fewer than <paramref name="take"/> at the end; or why they could not be read.</returns>
    public Task<Result<IReadOnlyList<TimelinePhoto>, string>> PageAsync(TimelineRange range, TimelineCursor? after, int take, TimelineFilter filter, CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<TimelinePhoto>>(async (context, token) =>
        {
            var tomorrow = Tomorrow();
            var photos = Filtered(context, filter).Where(photo => photo.TimelineDate != null && photo.TimelineDate < tomorrow);
            if (range.From is { } from) photos = photos.Where(photo => photo.TimelineDate >= from);
            if (range.Before is { } before) photos = photos.Where(photo => photo.TimelineDate < before);
            if (after is { } cursor) photos = photos.Where(photo => photo.TimelineDate < cursor.Taken || (photo.TimelineDate == cursor.Taken && photo.ItemId.CompareTo(cursor.ItemId) > 0));

            return await WithMarksAsync(context, await photos.OrderByDescending(photo => photo.TimelineDate).ThenBy(photo => photo.ItemId).Take(take).ToListAsync(token), token);
        }, cancellationToken);

    /// <summary>Pairs each photo of a page with its marks, keeping the order.</summary>
    internal static async Task<IReadOnlyList<TimelinePhoto>> WithMarksAsync(PhotoIndexDbContext context, List<Photo> page, CancellationToken cancellationToken)
    {
        var ids = page.ConvertAll(photo => photo.ItemId);
        var marks = await context.PhotoMarks.AsNoTracking().Where(mark => ids.Contains(mark.ItemId)).ToDictionaryAsync(mark => mark.ItemId, cancellationToken);

        return page.ConvertAll(photo => new TimelinePhoto(photo, marks.GetValueOrDefault(photo.ItemId)));
    }

    private IQueryable<Photo> Undated(IQueryable<Photo> photos)
    {
        var tomorrow = Tomorrow();

        return photos.Where(photo => photo.TimelineDate == null || photo.TimelineDate >= tomorrow);
    }

    // The start of tomorrow on this machine's clock: a photo dated then or later is in the future.
    private DateTime Tomorrow() => clock.GetLocalNow().Date.AddDays(1);

    /// <summary>The photos the filter lets through, untracked.</summary>
    internal static IQueryable<Photo> Filtered(PhotoIndexDbContext context, TimelineFilter filter)
    {
        var photos = context.Photos.AsNoTracking();
        if (filter.AccountId is { } account) photos = photos.Where(photo => photo.AccountId == account);
        if (filter.FavouritesOnly) photos = photos.Where(photo => context.PhotoMarks.Any(mark => mark.ItemId == photo.ItemId && mark.Favourite));
        if (filter.HideNeverShown) photos = photos.Where(photo => !context.PhotoMarks.Any(mark => mark.ItemId == photo.ItemId && mark.NeverShow));
        if (Place(filter) is { } place)
        {
            photos = photos.Where(photo => EF.Functions.Collate(photo.Town, "NOCASE") == place || EF.Functions.Collate(photo.Region, "NOCASE") == place
                                           || EF.Functions.Collate(photo.Country, "NOCASE") == place);
        }

        return photos;
    }

    private static (string Where, object[] Parameters) Where(TimelineFilter filter, DateTime tomorrow)
    {
        List<string> conditions = ["p.TimelineDate IS NOT NULL", "p.TimelineDate < {0}", "p.Kind <> 'Other'"];
        List<object> parameters = [tomorrow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)];
        if (filter.AccountId is { } account)
        {
            // EF stores a Guid as upper-case text.
            conditions.Add($"p.AccountId = {{{parameters.Count}}}");
            parameters.Add(account.ToString().ToUpperInvariant());
        }

        if (filter.FavouritesOnly) conditions.Add("EXISTS (SELECT 1 FROM PhotoMarks m WHERE m.ItemId = p.ItemId AND m.Favourite)");
        if (filter.HideNeverShown) conditions.Add("NOT EXISTS (SELECT 1 FROM PhotoMarks m WHERE m.ItemId = p.ItemId AND m.NeverShow)");
        if (Place(filter) is { } place)
        {
            var index = parameters.Count;
            conditions.Add($"(p.Town = {{{index}}} COLLATE NOCASE OR p.Region = {{{index}}} COLLATE NOCASE OR p.Country = {{{index}}} COLLATE NOCASE)");
            parameters.Add(place);
        }

        return ($"WHERE {string.Join(" AND ", conditions)}", [.. parameters]);
    }

    private static string? Place(TimelineFilter filter) => string.IsNullOrWhiteSpace(filter.Place) ? null : filter.Place.Trim();

    private static DateOnly Start(string bucket) => DateOnly.ParseExact(bucket.Length switch { 4 => bucket + "-01-01", 7 => bucket + "-01", _ => bucket }, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed record BucketRow(string Bucket, int Count, string Newest, Guid CoverItemId);
}
