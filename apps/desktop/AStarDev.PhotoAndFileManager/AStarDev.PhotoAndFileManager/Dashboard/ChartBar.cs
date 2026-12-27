namespace AStarDev.PhotoAndFileManager.Dashboard;

/// <summary>One bar of a <see cref="BarChart"/>.</summary>
/// <param name="Label">What the bar counts, shown on the category axis.</param>
/// <param name="Value">How many.</param>
internal sealed record ChartBar(string Label, long Value);
