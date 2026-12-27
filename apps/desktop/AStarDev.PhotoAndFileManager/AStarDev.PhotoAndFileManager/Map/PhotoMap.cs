using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Timeline;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Map;

/// <summary>Where and when one photo was taken.</summary>
/// <param name="ItemId">CloudSync's item id.</param>
/// <param name="Latitude">The GPS latitude in degrees.</param>
/// <param name="Longitude">The GPS longitude in degrees.</param>
/// <param name="Taken">When it was taken (<see cref="Photo.TimelineDate"/>); <see langword="null"/> when undated.</param>
internal sealed record MapPoint(Guid ItemId, double Latitude, double Longitude, DateTime? Taken);

/// <summary>Reads the photo index for the map: the photos with a GPS position, how many have none, and the photos of a cluster or an area.</summary>
/// <param name="database">The photo index.</param>
internal sealed class PhotoMap(PhotoDatabase database)
{
    /// <summary>Lists the position of every photo the filters let through that has a GPS position.</summary>
    /// <param name="range">When they were taken; a bound leaves out undated photos.</param>
    /// <param name="filter">The account and favourites filters.</param>
    /// <returns>The points, in no order; or why they could not be read.</returns>
    public Task<Result<IReadOnlyList<MapPoint>, string>> PointsAsync(TimelineRange range, TimelineFilter filter, CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<MapPoint>>(
            async (context, token) => await InRange(PhotoTimeline.Filtered(context, filter), range).Where(photo => photo.Latitude != null && photo.Longitude != null)
                .Select(photo => new MapPoint(photo.ItemId, photo.Latitude!.Value, photo.Longitude!.Value, photo.TimelineDate)).ToListAsync(token),
            cancellationToken);

    /// <summary>Counts the photos the filters let through that have no GPS position, so an empty area is not mistaken for one without photos.</summary>
    /// <param name="range">When they were taken; a bound leaves out undated photos.</param>
    /// <param name="filter">The account and favourites filters.</param>
    /// <returns>How many; or why they could not be counted.</returns>
    public Task<Result<int, string>> UnlocatedCountAsync(TimelineRange range, TimelineFilter filter, CancellationToken cancellationToken)
        => database.ReadAsync(
            (context, token) => InRange(PhotoTimeline.Filtered(context, filter), range).CountAsync(photo => photo.Latitude == null || photo.Longitude == null, token),
            cancellationToken);

    /// <summary>Reads photos by item id, such as one page of a cluster.</summary>
    /// <param name="ids">The item ids, in the order wanted.</param>
    /// <returns>The photos still in the index, in that order, with their marks; or why they could not be read.</returns>
    public Task<Result<IReadOnlyList<TimelinePhoto>, string>> PhotosAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var found = await context.Photos.AsNoTracking().Where(photo => ids.Contains(photo.ItemId)).ToDictionaryAsync(photo => photo.ItemId, token);

            return await PhotoTimeline.WithMarksAsync(context, [.. ids.Where(found.ContainsKey).Select(id => found[id])], token);
        }, cancellationToken);

    private static IQueryable<Photo> InRange(IQueryable<Photo> photos, TimelineRange range)
    {
        if (range.From is { } from) photos = photos.Where(photo => photo.TimelineDate >= from);
        if (range.Before is { } before) photos = photos.Where(photo => photo.TimelineDate < before);

        return photos;
    }
}
