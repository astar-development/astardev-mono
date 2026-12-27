using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>
/// Computes the perceptual hashes of every photo on disk that is not hashed yet, or was hashed by an older <see cref="PerceptualHash.Version"/>, in the background.
/// It waits for a photo's metadata to be read first, so the hash is taken with the photo upright by its recorded orientation.
/// See <see cref="PhotoStageWorker"/> for batching, pausing and picking up photos the sync queued again.
/// </summary>
/// <param name="database">The photo index database.</param>
/// <param name="threads">How many threads hash files; clamped to 1 or 2.</param>
/// <param name="time">Drives the idle interval.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
internal sealed class PerceptualHashWorker(PhotoDatabase database, int threads, TimeProvider time, ILogger<PerceptualHashWorker> logger)
    : PhotoStageWorker(database, threads, time, photo => !photo.IsVideo && photo.MetadataState != ProcessingState.Pending
        && (photo.PerceptualHashState == ProcessingState.Pending || (photo.PerceptualHashState == ProcessingState.Done && photo.HashVersion != PerceptualHash.Version)))
{
    /// <summary>The configuration key that sets how many threads hash files: 1 or 2.</summary>
    public const string ThreadsKey = "PhotoIndex:HashThreads";

    /// <inheritdoc/>
    protected override Func<Photo, PhotoIndexDbContext, bool> Process(Photo photo)
        => PerceptualHash.Compute(photo.LocalPath!, photo.Orientation).Match(
            hashes => (Func<Photo, PhotoIndexDbContext, bool>)((row, _) =>
            {
                (row.PerceptualHashState, row.PerceptualHashFailure) = (ProcessingState.Done, null);
                (row.DHash, row.PHash, row.HashVersion, row.PairsFound) = (hashes.DHash, hashes.PHash, PerceptualHash.Version, false);

                return true;
            }),
            problem => (row, _) =>
            {
                (row.PerceptualHashState, row.PerceptualHashFailure) = (problem.State, problem.Reason);
                (row.DHash, row.PHash, row.HashVersion, row.PairsFound) = (null, null, null, false);

                return false;
            });

    /// <inheritdoc/>
    protected override void LogBatch(int done, int notDone) => PhotoIndexLog.HashBatchCommitted(logger, done, notDone);

    /// <inheritdoc/>
    protected override void LogFailure(string reason) => PhotoIndexLog.HashFailed(logger, reason);
}
