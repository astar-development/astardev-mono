using AStarDev.CloudSync.Presentation.Home;

namespace AStarDev.CloudSync.Presentation.Diagnostics;

/// <summary>One health check, ready to show as it is.</summary>
/// <param name="Name">The name the check is registered under in the daemon.</param>
/// <param name="Status">The rating of the check as colour, icon and text.</param>
internal sealed record HealthCheckRowViewModel(string Name, StatusIndicatorViewModel Status);
