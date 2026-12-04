namespace AStarDev.CloudSync.IPC;

/// <summary>Published once when syncing paused by <see cref="PauseSync"/> has been resumed by <see cref="ResumeSync"/>. A client that connects later reads <see cref="SyncStatusView.IsPaused"/>.</summary>
public sealed record SyncResumed : IEvent;
