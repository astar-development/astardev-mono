namespace AStarDev.CloudSync.IPC;

/// <summary>Whether duplicate copies can be removed on this machine, answering <see cref="GetDuplicateRemovalSupport"/>.</summary>
/// <param name="Support">Available, or why not.</param>
public sealed record DuplicateRemovalSupportView(DuplicateRemovalSupport Support);
