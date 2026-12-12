namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon to remove tags from files named by their absolute local path, undoing <see cref="TagFilesByPath"/>, for example when a photo's location changed or an automatic tag was wrong.
/// Each tag's category and term are found by name and text as <see cref="TagFilesByPath"/> finds them, but never created. Only the link between the file and the term goes;
/// the term stays, so other files keep it. A tag that no file holds is skipped. Each removed link is recorded in the audit trail.
/// Read what happened to each path with <see cref="GetFileTagging"/>: <see cref="PathTaggingOutcome.Untagged"/>, <see cref="PathTaggingOutcome.NotYetKnown"/> or <see cref="PathTaggingOutcome.OutsideScope"/>.
/// The whole command must fit the 1 MiB IPC frame. Safe to send twice.
/// Answered with a <see cref="CommandResult"/>: <see cref="CommandOutcome.Accepted"/> once every path was tried; <see cref="CommandOutcome.Rejected"/> in recovery mode or when the store fails, in which case the command can be sent again;
/// <see cref="CommandOutcome.ValidationError"/> when it names no file.
/// </summary>
/// <param name="TaggingId">Chosen by the caller, new for every command; it reads the result.</param>
/// <param name="Files">The files and the tags to remove from each.</param>
/// <example>
/// <code>
/// await client.SendAsync(new UntagFilesByPath(taggingId, [new PathTags("/home/ada/Pictures/beach.jpg", [new PathTag("Spain", "Place")])]), cancellationToken);
/// </code>
/// </example>
public sealed record UntagFilesByPath(Guid TaggingId, IReadOnlyList<PathTags> Files) : ICommand;
