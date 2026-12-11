namespace AStarDev.PhotoManager.PhotoIndex;

/// <summary>What the metadata worker is doing.</summary>
internal enum PhotoMetadataState
{
    /// <summary>Not run yet.</summary>
    Starting,

    /// <summary>Reading the photos still to do.</summary>
    Reading,

    /// <summary>Every photo on disk has been read; the worker looks again later.</summary>
    Idle,

    /// <summary>The last run failed; the next run tries again.</summary>
    Failed
}

/// <summary>The metadata worker's progress, as shown to the user.</summary>
/// <param name="State">What the worker is doing, or was doing when paused.</param>
/// <param name="Pending">How many photos on disk are still to be read.</param>
/// <param name="Paused">Whether the user paused the worker.</param>
/// <param name="Reason">Why the last run failed; set only with <see cref="PhotoMetadataState.Failed"/>.</param>
internal sealed record PhotoMetadataStatus(PhotoMetadataState State, long Pending, bool Paused = false, string? Reason = null)
{
    /// <summary>Before the first run.</summary>
    public static readonly PhotoMetadataStatus Starting = new(PhotoMetadataState.Starting, 0);
}
