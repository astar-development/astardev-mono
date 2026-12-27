using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Cleanup;

/// <summary>
/// Scores each photo for blur and exposure in the background, once its perceptual hash is done: its <see cref="Duplicates.Sharpness"/> and the shares of nearly black
/// and nearly white pixels, measured on the upright photo decoded at <see cref="Duplicates.Sharpness.EdgePixels"/>. The clean-up screen and the burst keeper read the scores.
/// A photo the hash worker could not decode is skipped with its reason; a changed file is scored again.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="threads">How many photos are scored at once.</param>
/// <param name="time">Drives the idle interval.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
internal sealed class PhotoQualityWorker(PhotoDatabase database, int threads, TimeProvider time, ILogger<PhotoQualityWorker> logger)
    : PhotoStageWorker(database, threads, time, photo => photo.PerceptualHashState != ProcessingState.Pending
        && (photo.QualityState == ProcessingState.Pending || (photo.QualityState == ProcessingState.Done && photo.QualityVersion != Version)))
{
    /// <summary>The configuration key for how many photos are scored at once.</summary>
    public const string ThreadsKey = "PhotoIndex:QualityThreads";

    /// <summary>The way the scores are measured; photos scored another way are scored again.</summary>
    public const int Version = 1;

    /// <inheritdoc/>
    protected override Func<Photo, PhotoIndexDbContext, bool> Process(Photo photo)
    {
        if (photo.PerceptualHashState != ProcessingState.Done) return Done(ProcessingState.Skipped, photo.PerceptualHashFailure ?? "The photo cannot be decoded here.", null, null);
        if (PhotoRenderer.Upright(photo.LocalPath!, photo.Orientation, Sharpness.EdgePixels) is not Option<SKImage>.Some upright)
        {
            return Done(ProcessingState.Failed, "The file could not be decoded.", null, null);
        }

        using var image = upright.Value;

        return (Sharpness.Measure(image), Exposure.Measure(image)) is (Option<double>.Some sharpness, Option<ExposureShares>.Some exposure)
            ? Done(ProcessingState.Done, null, sharpness.Value, exposure.Value)
            : Done(ProcessingState.Failed, "The image could not be read.", null, null);
    }

    /// <inheritdoc/>
    protected override void LogBatch(int done, int notDone) => CleanupLog.QualityBatchCommitted(logger, done, notDone);

    /// <inheritdoc/>
    protected override void LogFailure(string reason) => CleanupLog.QualityFailed(logger, reason);

    private static Func<Photo, PhotoIndexDbContext, bool> Done(ProcessingState state, string? reason, double? sharpness, ExposureShares? exposure)
        => (row, _) =>
        {
            (row.QualityState, row.QualityFailure, row.QualityVersion) = (state, reason, state == ProcessingState.Done ? Version : null);
            (row.Sharpness, row.DarkShare, row.BrightShare) = (sharpness, exposure?.Dark, exposure?.Bright);

            return state == ProcessingState.Done;
        };
}
