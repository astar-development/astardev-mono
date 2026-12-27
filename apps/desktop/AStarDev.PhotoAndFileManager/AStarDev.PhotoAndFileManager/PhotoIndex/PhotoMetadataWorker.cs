using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Places;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>
/// Reads the metadata of every photo whose <see cref="Photo.MetadataState"/> is <see cref="ProcessingState.Pending"/> and that is on disk, in the background.
/// Photos that are not on disk stay pending until they are. See <see cref="PhotoStageWorker"/> for batching, pausing and picking up photos the sync queued again.
/// </summary>
/// <param name="database">The photo index database.</param>
/// <param name="threads">How many threads read files; clamped to 1 or 2.</param>
/// <param name="time">Drives the idle interval; its local time zone dates photos that record no date.</param>
/// <param name="gazetteer">Names the town, region and country of a photo's GPS position.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
internal sealed class PhotoMetadataWorker(PhotoDatabase database, int threads, TimeProvider time, Gazetteer gazetteer, ILogger<PhotoMetadataWorker> logger)
    : PhotoStageWorker(database, threads, time, photo => !photo.IsVideo && photo.MetadataState == ProcessingState.Pending)
{
    /// <summary>The configuration key that sets how many threads read files: 1 or 2.</summary>
    public const string ThreadsKey = "PhotoIndex:MetadataThreads";

    /// <inheritdoc/>
    protected override Func<Photo, PhotoIndexDbContext, bool> Process(Photo photo)
        => PhotoMetadataReader.Read(photo.LocalPath!, photo.ModifiedUtc, Time.LocalTimeZone).Match(
            metadata =>
            {
                var place = metadata is { Latitude: { } latitude, Longitude: { } longitude } ? gazetteer.Locate(latitude, longitude).ToNullable() : null;

                return (Func<Photo, PhotoIndexDbContext, bool>)((row, _) => Apply(row, metadata, place));
            },
            problem => (row, _) =>
            {
                (row.MetadataState, row.MetadataFailure) = (problem.State, problem.Reason);

                return false;
            });

    /// <inheritdoc/>
    protected override void LogBatch(int done, int notDone) => PhotoIndexLog.MetadataBatchRead(logger, done, notDone);

    /// <inheritdoc/>
    protected override void LogFailure(string reason) => PhotoIndexLog.MetadataFailed(logger, reason);

    private static bool Apply(Photo photo, PhotoMetadata metadata, GeoPlace? place)
    {
        (photo.MetadataState, photo.MetadataFailure) = (ProcessingState.Done, null);
        (photo.DateTaken, photo.DateTakenOffsetMinutes, photo.DateTakenEstimated) = (metadata.DateTaken, metadata.DateTakenOffsetMinutes, metadata.DateTakenEstimated);
        (photo.Width, photo.Height, photo.Orientation, photo.CameraMake, photo.CameraModel) = (metadata.Width, metadata.Height, metadata.Orientation, metadata.CameraMake, metadata.CameraModel);
        (photo.Latitude, photo.Longitude, photo.SubSecondTime, photo.BurstId) = (metadata.Latitude, metadata.Longitude, metadata.SubSecondTime, metadata.BurstId);
        (photo.Town, photo.Region, photo.Country) = (place?.Town, place?.Region, place?.Country);

        return true;
    }
}
