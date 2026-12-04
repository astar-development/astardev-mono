namespace AStarDev.CloudSync.IPC;

/// <summary>Asks the daemon whether it can move files to the desktop trash on this machine, so the screen can disable removal and say why.</summary>
public sealed record GetDuplicateRemovalSupport : IQuery<DuplicateRemovalSupportView>;
