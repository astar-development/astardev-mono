namespace AStarDev.PhotoAndFileManager.Dashboard;

/// <summary>The colours a <see cref="BarChart"/> is drawn in, as hex strings: one series hue, and recessive inks for the text, gridlines and baseline.</summary>
/// <param name="Series">The bars.</param>
/// <param name="Text">Axis labels and tooltip text.</param>
/// <param name="Grid">Gridlines.</param>
/// <param name="Baseline">The zero line the bars stand on.</param>
/// <param name="Surface">The tooltip background.</param>
internal sealed record ChartPalette(string Series, string Text, string Grid, string Baseline, string Surface)
{
    /// <summary>For the light theme.</summary>
    public static readonly ChartPalette Light = new("#257de0", "#666666", "#e7e7e7", "#c2c2c2", "#ffffff");

    /// <summary>For the dark theme.</summary>
    public static readonly ChartPalette Dark = new("#338ced", "#9c9c9c", "#303030", "#474747", "#191919");
}
