namespace AStarDev.PhotoAndFileManager.Dashboard;

/// <summary>What the dashboard is showing.</summary>
internal enum DashboardState
{
    /// <summary>No figures yet.</summary>
    Loading,

    /// <summary>The figures of the last refresh.</summary>
    Ready,

    /// <summary>The last refresh failed; any earlier figures stay on screen.</summary>
    Unavailable
}
