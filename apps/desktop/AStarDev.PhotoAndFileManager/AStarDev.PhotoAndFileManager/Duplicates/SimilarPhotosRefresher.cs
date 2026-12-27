using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Duplicates;

/// <summary>
/// Refreshes the similar photo pairs in the background: every <see cref="PhotoStageWorker.IdleInterval"/>, once the perceptual hash worker has nothing left to hash,
/// so photos are paired after indexing rather than while their hashes still change. A refresh with nothing new or changed reads almost nothing.
/// </summary>
/// <param name="similar">Finds and caches the pairs.</param>
/// <param name="hashes">The perceptual hash worker whose idle state starts a refresh.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="logger">Receives counts and failures, never paths.</param>
internal sealed class SimilarPhotosRefresher(SimilarPhotos similar, PerceptualHashWorker hashes, TimeProvider time, ILogger<SimilarPhotosRefresher> logger) : BackgroundService
{
    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                if (hashes.Status.State == PhotoWorkerState.Idle)
                {
                    switch (await similar.RefreshAsync(stoppingToken))
                    {
                        case Ok<SimilarityRefresh, string> { Value.Checked: > 0 } refreshed:
                            PhotoIndexLog.SimilarRefreshed(logger, refreshed.Value.Checked, refreshed.Value.Pairs);
                            break;
                        case Fail<SimilarityRefresh, string> failed:
                            PhotoIndexLog.SimilarRefreshFailed(logger, failed.Error);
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
