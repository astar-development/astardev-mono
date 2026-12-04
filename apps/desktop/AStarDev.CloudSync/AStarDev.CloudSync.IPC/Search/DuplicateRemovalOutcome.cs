namespace AStarDev.CloudSync.IPC;

/// <summary>What happened to one copy chosen for removal.</summary>
public enum DuplicateRemovalOutcome
{
    /// <summary>The file is in the desktop trash; the next sync deletes it from the cloud.</summary>
    Removed,

    /// <summary>Nothing in the group was removed because the copies chosen were every copy it holds.</summary>
    EveryCopyChosen,

    /// <summary>Nothing in the group was removed because a chosen copy, or every kept copy, no longer matches the group's size and hash, or is gone.</summary>
    GroupChanged,

    /// <summary>The trash refused the file, which stays in place.</summary>
    TrashFailed,

    /// <summary>Nothing in the group was removed because its copies could not be read.</summary>
    Failed
}
