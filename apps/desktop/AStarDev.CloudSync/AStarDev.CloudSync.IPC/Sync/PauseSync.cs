namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon to pause all sync jobs. No new operation, crawl or delta poll starts afterwards, while operations already running finish. The pause survives a daemon restart.
/// Sending it twice is safe. Answered <see cref="CommandOutcome.Rejected"/> with a message for the user when the pause cannot be saved.
/// </summary>
/// <example>
/// <code>
/// var result = await client.SendAsync(new PauseSync(), cancellationToken);
/// </code>
/// </example>
public sealed record PauseSync : ICommand;
