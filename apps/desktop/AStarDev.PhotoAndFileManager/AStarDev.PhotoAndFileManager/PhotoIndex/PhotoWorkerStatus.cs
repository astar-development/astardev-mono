namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>What a background photo worker, such as the metadata reader or the hasher, is doing.</summary>
internal enum PhotoWorkerState
{
    /// <summary>Not run yet.</summary>
    Starting,

    /// <summary>Getting ready before the first batch, such as downloading a model.</summary>
    Preparing,

    /// <summary>Working through the photos still to do.</summary>
    Working,

    /// <summary>Every photo it can do is done; the worker looks again later.</summary>
    Idle,

    /// <summary>The last run failed; the next run tries again.</summary>
    Failed
}

/// <summary>A background photo worker's progress, as shown to the user.</summary>
/// <param name="State">What the worker is doing, or was doing when paused.</param>
/// <param name="Pending">How many photos it can do are still to do.</param>
/// <param name="Paused">Whether the user paused the worker.</param>
/// <param name="Reason">Why the last run failed; set only with <see cref="PhotoWorkerState.Failed"/>.</param>
internal sealed record PhotoWorkerStatus(PhotoWorkerState State, long Pending, bool Paused = false, string? Reason = null)
{
    /// <summary>Before the first run.</summary>
    public static readonly PhotoWorkerStatus Starting = new(PhotoWorkerState.Starting, 0);
}
