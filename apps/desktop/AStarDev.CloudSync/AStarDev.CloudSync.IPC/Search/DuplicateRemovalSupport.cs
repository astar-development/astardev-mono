namespace AStarDev.CloudSync.IPC;

/// <summary>Whether the daemon can move files to the desktop trash.</summary>
public enum DuplicateRemovalSupport
{
    /// <summary>Copies can be removed.</summary>
    Available,

    /// <summary>Removal is supported on Linux only.</summary>
    NotLinux,

    /// <summary>The <c>gio</c> tool that moves files to the trash is not installed.</summary>
    TrashToolMissing
}
