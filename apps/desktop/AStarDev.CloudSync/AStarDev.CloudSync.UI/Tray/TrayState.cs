using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Dashboard;
using AStarDev.CloudSync.UI.Home;

namespace AStarDev.CloudSync.UI.Tray;

/// <summary>What the tray icon conveys for one trust level: a distinct icon and tooltip text, so meaning never rests on colour alone.</summary>
/// <param name="Level">The trust level shown.</param>
/// <param name="IconKey">The theme resource key of the matching icon geometry, the same one <see cref="StatusIndicatorViewModel"/> uses.</param>
/// <param name="ToolTip">The localised tooltip. Different for every level and never blank.</param>
internal sealed record TrayState(TrustLevel Level, string IconKey, string ToolTip)
{
    /// <summary>The tray state for <paramref name="level"/>.</summary>
    /// <param name="level">The level to convey.</param>
    /// <param name="localisation">Supplies the tooltip text.</param>
    public static TrayState For(TrustLevel level, ILocalisationService localisation) => new(level, $"Icon.Trust.{level}", localisation.Get(LocalisationKey.From($"Tray.State.{level}")));

    /// <summary>The tooltip for <paramref name="level"/>, saying how many conflicts need review when there are any.</summary>
    /// <param name="level">The level to convey.</param>
    /// <param name="conflictCount">How many conflicts wait for the user. Zero or less adds nothing.</param>
    /// <param name="localisation">Supplies the tooltip text.</param>
    /// <param name="paused">Whether syncing is paused, which the tooltip then says instead of the level.</param>
    public static string ToolTipFor(TrustLevel level, int conflictCount, ILocalisationService localisation, bool paused = false)
    {
        var state = paused ? localisation.Get(TrayText.State_Paused) : For(level, localisation).ToolTip;

        return conflictCount > 0 ? localisation.FormatCount(TrayText.ToolTip_Conflicts, conflictCount, ("state", state), ("count", conflictCount)) : state;
    }
}
