namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon to attach tags to files named by their absolute local path, for a program that saves files into a synced folder, such as a wallpaper scraper.
/// Each tag's category is found by name, or created, and its term is found by text in that category, or created as an external term; both ignore case, and an existing term is never changed.
/// A tag whose term the user ignored is not attached, and the term stays ignored. The links survive every reclassify. Read what happened to each path with <see cref="GetFileTagging"/>.
/// The whole command must fit the 1 MiB IPC frame; send a large set of files in several commands. Safe to send twice.
/// Answered with a <see cref="CommandResult"/>: <see cref="CommandOutcome.Accepted"/> once every path was tried; <see cref="CommandOutcome.Rejected"/> in recovery mode or when the store fails, in which case the command can be sent again;
/// <see cref="CommandOutcome.ValidationError"/> when it names no file.
/// </summary>
/// <param name="TaggingId">Chosen by the caller, new for every command; it reads the result.</param>
/// <param name="Files">The files and the tags of each.</param>
/// <example>
/// <code>
/// await client.SendAsync(new TagFilesByPath(taggingId, [new PathTags("/home/ada/Pictures/Jane_Doe_1.jpg", [new PathTag("Jane Doe", "People")])]), cancellationToken);
/// </code>
/// </example>
public sealed record TagFilesByPath(Guid TaggingId, IReadOnlyList<PathTags> Files) : ICommand;
