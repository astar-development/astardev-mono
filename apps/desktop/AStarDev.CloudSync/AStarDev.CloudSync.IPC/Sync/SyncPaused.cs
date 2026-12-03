namespace AStarDev.CloudSync.IPC;

/// <summary>Published once when all syncing has been paused by <see cref="PauseSync"/>. A client that connects later reads <see cref="SyncStatusView.IsPaused"/>.</summary>
public sealed record SyncPaused : IEvent;
