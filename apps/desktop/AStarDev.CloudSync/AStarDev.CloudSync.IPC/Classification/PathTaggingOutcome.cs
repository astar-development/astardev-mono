namespace AStarDev.CloudSync.IPC;

/// <summary>What happened to one path of a <see cref="TagFilesByPath"/>.</summary>
public enum PathTaggingOutcome
{
    /// <summary>The file's tags are attached, except those whose term the user ignored.</summary>
    Tagged,

    /// <summary>The path lies inside a sync scope but the daemon has not recorded the file yet; send it again later.</summary>
    NotYetKnown,

    /// <summary>The path lies outside every sync scope, so the file can never be tagged; do not send it again.</summary>
    OutsideScope
}
