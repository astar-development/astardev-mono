namespace AStarDev.CloudSync.IPC;

/// <summary>How a dead-lettered operation can be resolved, as the UI sends it in <see cref="ResolveAllDeadLetters"/>.</summary>
public enum DeadLetterResolution
{
    /// <summary>Put the operation back in the queue with its attempts reset, as <see cref="RetryOperation"/> does.</summary>
    Retry,

    /// <summary>Drop the operation for good, as <see cref="IgnoreOperation"/> does.</summary>
    Ignore
}
