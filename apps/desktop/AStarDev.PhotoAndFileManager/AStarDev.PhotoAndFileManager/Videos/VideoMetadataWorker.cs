using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Videos;

/// <summary>
/// Reads each video's duration, size, codec and recording time with <see cref="VideoProbe"/> in the background, in place of the photo metadata worker, which leaves videos alone.
/// Without ffprobe the worker stops with how to install it, shown once in its status, and tries again at its next run.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="probe">Runs ffprobe.</param>
/// <param name="threads">How many videos are read at once.</param>
/// <param name="time">Drives the idle interval.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
internal sealed class VideoMetadataWorker(PhotoDatabase database, VideoProbe probe, int threads, TimeProvider time, ILogger<VideoMetadataWorker> logger)
    : PhotoStageWorker(database, threads, time, photo => photo.IsVideo && photo.MetadataState == ProcessingState.Pending)
{
    /// <summary>The configuration key for how many videos are read at once.</summary>
    public const string ThreadsKey = "PhotoIndex:VideoThreads";

    /// <inheritdoc/>
    protected override Task<Result<Unit, string>> PrepareAsync(CancellationToken cancellationToken) => probe.CheckAsync(cancellationToken);

    /// <inheritdoc/>
    protected override Func<Photo, PhotoIndexDbContext, bool> Process(Photo photo) => throw new NotSupportedException("Videos are read with ProcessAsync.");

    /// <inheritdoc/>
    protected override async Task<Func<Photo, PhotoIndexDbContext, bool>> ProcessAsync(Photo photo, CancellationToken cancellationToken)
        => (await probe.ReadAsync(photo.LocalPath!, cancellationToken)).Match(
            details => (Func<Photo, PhotoIndexDbContext, bool>)((row, _) =>
            {
                (row.MetadataState, row.MetadataFailure) = (ProcessingState.Done, null);
                (row.DurationSeconds, row.Width, row.Height, row.VideoCodec) = (details.Duration?.TotalSeconds, details.Width, details.Height, details.Codec);
                var local = details.Recorded?.ToLocalTime();
                (row.DateTaken, row.DateTakenOffsetMinutes, row.DateTakenEstimated) = (local?.DateTime, (int?)local?.Offset.TotalMinutes, local is null ? null : false);

                return true;
            }),
            reason => (row, _) =>
            {
                (row.MetadataState, row.MetadataFailure) = (ProcessingState.Failed, reason);

                return false;
            });

    /// <inheritdoc/>
    protected override void LogBatch(int done, int notDone) => VideoLog.BatchCommitted(logger, done, notDone);

    /// <inheritdoc/>
    protected override void LogFailure(string reason) => VideoLog.Failed(logger, reason);
}
