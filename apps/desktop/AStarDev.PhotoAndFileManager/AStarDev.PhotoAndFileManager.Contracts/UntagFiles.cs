using AStarDev.CloudSync.IPC;

namespace AStarDev.PhotoAndFileManager.Contracts;

/// <summary>
/// Asks the photo and file manager to remove tags from files named by their absolute local path, undoing <see cref="TagFiles"/>.
/// Categories and terms are found as <see cref="TagFiles"/> finds them, but never added, and the term stays for other files. A tag the file does not have is skipped.
/// Sent, limited and answered as <see cref="TagFiles"/> is. Safe to send twice.
/// </summary>
/// <param name="RequestId">Chosen by the caller, new for every command; it reads the result.</param>
/// <param name="Files">The files and the tags to remove from each.</param>
/// <example>
/// <code>
/// await client.SendAsync(new UntagFiles(requestId, [new FileToTag("/home/ada/Pictures/beach.jpg", [new TagName("Spain", "Place")])]), cancellationToken);
/// </code>
/// </example>
public sealed record UntagFiles(Guid RequestId, IReadOnlyList<FileToTag> Files) : ICommand;
