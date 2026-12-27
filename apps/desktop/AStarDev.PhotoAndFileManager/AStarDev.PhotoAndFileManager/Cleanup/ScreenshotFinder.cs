using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Tags;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Cleanup;

/// <summary>
/// Checks photos for screenshots with <see cref="ScreenshotRules"/> in the background and records the rule that fired in <see cref="Photo.ScreenshotRule"/>:
/// every <see cref="PhotoStageWorker.IdleInterval"/> once the metadata worker is idle, as the screen size rule needs a photo's size and camera.
/// A photo is checked again when its file changes or its AI tags are scored or reviewed.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="tags">The AI tag threshold, for the <c>screenshot</c> tag.</param>
/// <param name="metadata">The metadata worker, whose idle state starts a run.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
internal sealed class ScreenshotFinder(PhotoDatabase database, TagSettings tags, PhotoStageWorker metadata, TimeProvider time, ILogger<ScreenshotFinder> logger) : BackgroundService
{
    /// <summary>The AI tag that marks a screenshot.</summary>
    public const string AiTerm = "screenshot";

    /// <summary>How many photos are checked together.</summary>
    public const int BatchSize = 1000;

    /// <summary>Checks every photo not checked since it last changed.</summary>
    /// <returns>How many photos were checked, and how many of them are screenshots.</returns>
    public async Task<Result<(int Checked, int Found), string>> RunAsync(CancellationToken cancellationToken)
    {
        var threshold = await tags.ThresholdAsync(cancellationToken);
        var (total, found) = (0, 0);
        while (true)
        {
            var batch = await database.ReadAsync(async (context, token) =>
            {
                var photos = await context.Photos.Where(photo => !photo.ScreenshotChecked && !photo.IsVideo && photo.MetadataState != ProcessingState.Pending).OrderBy(photo => photo.ItemId).Take(BatchSize).ToListAsync(token);
                var ids = photos.Select(photo => photo.ItemId).ToList();
                var tagged = (await context.PhotoTags.Where(tag => ids.Contains(tag.ItemId) && tag.Term == AiTerm && tag.Score > 0
                        && (tag.Review == TagReview.Accepted || (tag.Review == null && tag.Score >= threshold)))
                    .Select(tag => tag.ItemId).ToListAsync(token)).ToHashSet();
                foreach (var photo in photos)
                {
                    photo.ScreenshotRule = ScreenshotRules.Match(photo.RelativePath, photo.Width, photo.Height, photo.CameraMake, tagged.Contains(photo.ItemId));
                    photo.ScreenshotChecked = true;
                }

                _ = await context.SaveChangesAsync(token);

                return (photos.Count, photos.Count(photo => photo.ScreenshotRule is not null));
            }, cancellationToken);
            if (batch is Fail<(int, int), string> failed) return failed.Error;

            var (count, screenshots) = ((Ok<(int, int), string>)batch).Value;
            (total, found) = (total + count, found + screenshots);
            if (count < BatchSize) return (total, found);
        }
    }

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
                        case Ok<(int Checked, int Found), string> { Value.Checked: > 0 } done:
                            CleanupLog.ScreenshotsChecked(logger, done.Value.Checked, done.Value.Found);
                            break;
                        case Fail<(int Checked, int Found), string> failed:
                            CleanupLog.ScreenshotsFailed(logger, failed.Error);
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
}
