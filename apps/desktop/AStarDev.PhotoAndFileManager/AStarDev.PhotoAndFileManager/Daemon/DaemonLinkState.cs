namespace AStarDev.PhotoAndFileManager.Daemon;

/// <summary>Whether the photo and file manager can reach the CloudSync Daemon.</summary>
internal enum DaemonLinkState
{
    /// <summary>Not checked yet.</summary>
    Connecting,

    /// <summary>The Daemon answered and is running.</summary>
    Connected,

    /// <summary>The Daemon is stopped, unreachable or still starting.</summary>
    Unavailable
}
