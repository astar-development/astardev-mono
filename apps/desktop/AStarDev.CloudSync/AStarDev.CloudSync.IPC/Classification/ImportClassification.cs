namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Sends one part of a classification export file to import. Parts are sent in order under one <paramref name="ImportId"/>; part zero starts a new upload and drops an unfinished one. Nothing is written until the last part arrives, and then the whole file is checked first.
/// Answered with a <see cref="CommandResult"/>: <see cref="CommandOutcome.Accepted"/> when the part was taken, or for the last part when the file was imported; <see cref="CommandOutcome.ValidationError"/> when the file or the part is invalid, in which case nothing changed;
/// <see cref="CommandOutcome.Rejected"/> when the upload is no longer held or the database failed.
/// </summary>
/// <param name="ImportId">Chosen by the caller, new for every import.</param>
/// <param name="Part">The part sent, from zero.</param>
/// <param name="Parts">How many parts the file has in all.</param>
/// <param name="Content">The bytes of this part, at most <see cref="ClassificationTransferLimits.PartSize"/>.</param>
/// <example>
/// <code>
/// await client.SendAsync(new ImportClassification(Guid.NewGuid(), 0, 1, bytes), cancellationToken);
/// </code>
/// </example>
public sealed record ImportClassification(Guid ImportId, int Part, int Parts, byte[] Content) : ICommand;
