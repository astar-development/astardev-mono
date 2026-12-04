namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Resolves every dead-lettered operation in one transaction, including those the caller has not listed. Answered with <see cref="CommandOutcome.Accepted"/> once all are resolved,
/// <see cref="CommandOutcome.Rejected"/> with a message the UI can show when the daemon holds a number other than <paramref name="ExpectedTotal"/> or cannot write its queue,
/// or <see cref="CommandOutcome.ValidationError"/> for a resolution it does not know. Nothing changes unless the answer is accepted.
/// </summary>
/// <param name="Resolution">What to do with each operation.</param>
/// <param name="ExpectedTotal">The <see cref="DeadLettersView.Total"/> the user confirmed, so operations that gave up since are not resolved unseen.</param>
/// <example>
/// <code>
/// var result = await client.SendAsync(new ResolveAllDeadLetters(DeadLetterResolution.Retry, deadLetters.Total), cancellationToken);
/// </code>
/// </example>
public sealed record ResolveAllDeadLetters(DeadLetterResolution Resolution, int ExpectedTotal) : ICommand;
