using AStarDev.PhotoManager.Classification.Seeding;
using Microsoft.Extensions.Hosting;

namespace AStarDev.PhotoManager.Classification;

/// <summary>Applies a new seed when the app starts, then reclassifies every file when that is needed.</summary>
/// <param name="seeder">Applies the shipped seed.</param>
/// <param name="reclassifier">Reclassifies every file.</param>
/// <param name="enabled">Whether to do anything; see <see cref="PendingFileClassifier.EnabledKey"/>.</param>
internal sealed class ClassificationStartup(ClassificationSeeder seeder, Reclassifier reclassifier, bool enabled) : BackgroundService
{
    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            if (enabled && await seeder.SeedAsync(stoppingToken)) _ = await reclassifier.RunIfNeededAsync(null, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is closing; an unfinished run starts again next time.
        }
    }
}
