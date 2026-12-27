using AStarDev.PhotoAndFileManager.Classification.Copying;
using AStarDev.PhotoAndFileManager.Classification.Seeding;
using AStarDev.PhotoAndFileManager.Daemon;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.Extensions.Hosting;

namespace AStarDev.PhotoAndFileManager.Classification;

/// <summary>When the app starts, finishes the copy from CloudSync, applies a new seed, and then reclassifies every file when that is needed.</summary>
/// <param name="copy">Copies CloudSync's terms and tags once.</param>
/// <param name="seeder">Applies the shipped seed.</param>
/// <param name="ready">Told once the terms are in place.</param>
/// <param name="reclassifier">Reclassifies every file.</param>
/// <param name="pending">Classifies the files that were indexed before the terms were in place.</param>
/// <param name="time">Paces the attempts to copy.</param>
internal sealed class ClassificationStartup(
    ClassificationCopy copy, ClassificationSeeder seeder, ClassificationReady ready, Reclassifier reclassifier, PendingFileClassifier pending, TimeProvider time) : BackgroundService
{
    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // An incomplete copy starts over, which helps only once the index has been brought up to date.
            while (!await copy.RunAsync(stoppingToken)) await Task.Delay(copy.Status.State == CopyState.Incomplete ? PhotoIndexSync.DefaultInterval : DaemonConnection.RetryInterval, time, stoppingToken);

            var seeded = await seeder.SeedAsync(stoppingToken);
            ready.Set();
            if (seeded) _ = await reclassifier.RunIfNeededAsync(stoppingToken);
            await pending.RunAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is closing; an unfinished copy or run carries on next time.
        }
    }
}
