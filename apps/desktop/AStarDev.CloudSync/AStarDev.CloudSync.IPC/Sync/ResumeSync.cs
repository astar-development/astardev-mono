namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon to resume the sync jobs paused by <see cref="PauseSync"/>. Queued operations run again and every enabled job crawls and polls from its stored progress. Jobs held for another reason stay held.
/// Sending it while nothing is paused is safe. Answered <see cref="CommandOutcome.Rejected"/> with a message for the user when the daemon cannot resume, or when a job could not be started again.
/// </summary>
/// <example>
/// <code>
/// var result = await client.SendAsync(new ResumeSync(), cancellationToken);
/// </code>
/// </example>
public sealed record ResumeSync : ICommand;
