using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.People;

/// <summary>
/// Groups faces into people in the background: every <see cref="PhotoStageWorker.IdleInterval"/>, once the face worker has nothing left to do,
/// so a library's faces are grouped once rather than over and over while they are still being found.
/// </summary>
/// <param name="people">Groups the faces.</param>
/// <param name="faces">The face worker whose idle state starts a run.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="logger">Receives counts and failures, never names.</param>
internal sealed class FaceGrouper(PeopleStore people, FaceWorker faces, TimeProvider time, ILogger<FaceGrouper> logger) : BackgroundService
{
    /// <summary>Groups the faces found since the last run, if any.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        switch (await people.GroupAsync(cancellationToken))
        {
            case Ok<int, string> { Value: > 0 } grouped:
                PeopleLog.Grouped(logger, grouped.Value);
                break;
            case Fail<int, string> failed:
                PeopleLog.GroupingFailed(logger, failed.Error);
                break;
        }
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                if (faces.Status.State == PhotoWorkerState.Idle) await RunAsync(stoppingToken);

                await Task.Delay(PhotoStageWorker.IdleInterval, time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }
}
