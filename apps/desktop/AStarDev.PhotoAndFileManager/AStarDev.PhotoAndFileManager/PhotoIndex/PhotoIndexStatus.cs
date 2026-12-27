namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>What the photo index is doing.</summary>
internal enum PhotoIndexState
{
    /// <summary>Not run yet.</summary>
    Starting,

    /// <summary>Reading the image files from the daemon.</summary>
    Syncing,

    /// <summary>The last run completed.</summary>
    UpToDate,

    /// <summary>The daemon could not be reached; the next run tries again.</summary>
    Unavailable,

    /// <summary>The last run failed; the next run tries again.</summary>
    Failed
}

/// <summary>The photo index's progress, as shown to the user.</summary>
/// <param name="State">What the index is doing.</param>
/// <param name="Indexed">How many photos the index holds.</param>
/// <param name="Total">How many image files the daemon counts; <see langword="null"/> when it could not say.</param>
/// <param name="Reason">Why the last run failed, worded for the user; set only with <see cref="PhotoIndexState.Failed"/>.</param>
internal sealed record PhotoIndexStatus(PhotoIndexState State, long Indexed, long? Total, string? Reason = null)
{
    /// <summary>Before the first run.</summary>
    public static readonly PhotoIndexStatus Starting = new(PhotoIndexState.Starting, 0, null);
}
