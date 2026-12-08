namespace AStarDev.CloudSync.Presentation.Dashboard;

/// <summary>Counts of issues needing attention.</summary>
/// <param name="Conflicts">Unresolved conflicts. Zero is still shown.</param>
/// <param name="Errors">Errors needing attention. Zero is still shown.</param>
/// <param name="Warnings">Warnings. Zero is still shown.</param>
internal sealed record AttentionStatistics(int Conflicts, int Errors, int Warnings);
