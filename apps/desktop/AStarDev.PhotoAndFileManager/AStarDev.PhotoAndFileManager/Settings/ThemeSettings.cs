using AStarDev.Desktop.Theming;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Settings;

/// <summary>The theme the user chose, kept in the photo index's settings; <see cref="ThemeCatalogue.System"/> until they choose one.</summary>
/// <param name="database">The photo index.</param>
internal sealed class ThemeSettings(PhotoDatabase database)
{
    /// <summary>The setting's key.</summary>
    public const string Key = "Appearance:Theme";

    /// <summary>Reads the saved theme at start, before the window shows; the system theme when none is saved or the index cannot be read yet.</summary>
    /// <returns>The theme name, one of <see cref="ThemeCatalogue.LightAndDark"/>'s names.</returns>
    public string Theme()
        => Try.Run(() =>
        {
            using var context = database.CreateContext();

            return context.Settings.AsNoTracking().Where(setting => setting.Key == Key).Select(setting => setting.Value).FirstOrDefault();
        }).Match(saved => Known(saved) ?? ThemeCatalogue.System, _ => ThemeCatalogue.System);

    /// <summary>Saves the chosen theme.</summary>
    /// <returns><see cref="Unit"/>; or why it could not be saved.</returns>
    public Task<Result<Unit, string>> SaveAsync(string theme, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var setting = await context.Settings.FirstOrDefaultAsync(row => row.Key == Key, token) ?? context.Settings.Add(new PhotoIndexSetting { Key = Key }).Entity;
            setting.Value = theme;
            _ = await context.SaveChangesAsync(token);

            return Unit.Instance;
        }, cancellationToken);

    private static string? Known(string? saved) => ThemeCatalogue.LightAndDark.Names.FirstOrDefault(name => name == saved);
}
