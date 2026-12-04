namespace AStarDev.CloudSync.IPC;

/// <summary>One operation that gave up after its retries. It is never run again until <see cref="RetryOperation"/>, and stays listed until then or until <see cref="IgnoreOperation"/>.</summary>
/// <param name="OperationId">Identifies the operation in <see cref="RetryOperation"/> and <see cref="IgnoreOperation"/>.</param>
/// <param name="ItemId">The daemon's identity for the file or folder the operation acts on.</param>
/// <param name="Path">The item's path relative to its sync root: remote, else local, else last known; empty when the daemon does not know the item.</param>
/// <param name="Type">What the operation does, as its name, for example <c>UploadFile</c>.</param>
/// <param name="Attempts">How many times the daemon tried before giving up.</param>
/// <param name="LastError">Why the last attempt failed, worded as the daemon recorded it; <see langword="null"/> when no reason was recorded.</param>
/// <param name="CreatedUtc">When the operation was queued. The daemon does not record when it gave up.</param>
/// <param name="AccountName">The display name of the account whose sync job queued the operation; empty when the daemon cannot resolve it.</param>
public sealed record DeadLetterView(Guid OperationId, Guid ItemId, string Path, string Type, int Attempts, string? LastError, DateTimeOffset CreatedUtc, string AccountName);
