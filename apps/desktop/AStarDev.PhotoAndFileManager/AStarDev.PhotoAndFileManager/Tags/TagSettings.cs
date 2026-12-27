using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Tags;

/// <summary>The AI tag threshold, kept in the photo index's settings.</summary>
/// <param name="database">The photo index.</param>
internal sealed class TagSettings(PhotoDatabase database)
{
    /// <summary>The setting's key.</summary>
    public const string ThresholdKey = "AiTags:Threshold";

    /// <summary>The similarity an unreviewed tag must reach to be put on the photo, until the user sets another.</summary>
    public const float DefaultThreshold = 0.5f;

    /// <summary>The lowest threshold the user may set: the floor below which tags are not kept.</summary>
    public const float MinimumThreshold = PhotoTagger.Floor;

    /// <summary>The highest threshold the user may set.</summary>
    public const float MaximumThreshold = 0.95f;

    /// <summary>The threshold in force: the one saved, else <see cref="DefaultThreshold"/>, also when it cannot be read.</summary>
    public async Task<float> ThresholdAsync(CancellationToken cancellationToken)
        => (await database.ReadAsync((context, token) => context.Settings.AsNoTracking().Where(setting => setting.Key == ThresholdKey).Select(setting => setting.Value).FirstOrDefaultAsync(token), cancellationToken))
            .Match(saved => float.TryParse(saved, NumberStyles.Float, CultureInfo.InvariantCulture, out var threshold) ? threshold : DefaultThreshold, _ => DefaultThreshold);

    /// <summary>Saves <paramref name="threshold"/>, kept between <see cref="MinimumThreshold"/> and <see cref="MaximumThreshold"/>.</summary>
    /// <returns>The threshold saved; or why it could not be saved.</returns>
    public Task<Result<float, string>> SaveThresholdAsync(float threshold, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var kept = Math.Clamp(threshold, MinimumThreshold, MaximumThreshold);
            var setting = await context.Settings.FirstOrDefaultAsync(row => row.Key == ThresholdKey, token) ?? context.Settings.Add(new PhotoIndexSetting { Key = ThresholdKey }).Entity;
            setting.Value = kept.ToString(CultureInfo.InvariantCulture);
            _ = await context.SaveChangesAsync(token);

            return kept;
        }, cancellationToken);
}
