namespace AStarDev.CloudSync.IPC;

/// <summary>Includes or excludes one remote folder or file while preserving the selections around it.</summary>
/// <param name="SyncJobId">The job whose selection changes.</param>
/// <param name="RemoteRootId">The provider's id for the folder or file whose selection changes.</param>
/// <param name="Selected">True to include the folder; false to stop syncing it and its descendants.</param>
public sealed record SetSyncScopeSelection(Guid SyncJobId, string RemoteRootId, bool Selected) : ICommand;
