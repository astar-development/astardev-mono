namespace AStarDev.CloudSync.IPC;

/// <summary>What happened to one path of a <see cref="TagFilesByPath"/> or an <see cref="UntagFilesByPath"/>.</summary>
public enum PathTaggingOutcome
{
    /// <summary>The file's tags are attached, except those whose term the user ignored.</summary>
    Tagged,

    /// <summary>The path lies inside a sync scope but the daemon has not recorded the file yet; send it again later.</summary>
    NotYetKnown,

    /// <summary>The path lies outside every sync scope, so the file can never be tagged; do not send it again.</summary>
    OutsideScope,

    /// <summary>The file no longer holds the tags named; those it held are removed.</summary>
    Untagged
}
