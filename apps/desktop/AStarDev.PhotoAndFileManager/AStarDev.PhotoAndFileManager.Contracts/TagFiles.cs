using AStarDev.CloudSync.IPC;

namespace AStarDev.PhotoAndFileManager.Contracts;

/// <summary>
/// Asks the photo and file manager to tag files named by their absolute local path, for a program that saves files into a synced folder, such as a wallpaper scraper.
/// Each tag's category is found by name and its term by text in that category, both ignoring case; missing ones are added, and an existing term is never changed.
/// A term the user ignored is not put on the file. The tags survive every reclassify. Read what happened to each path with <see cref="GetTaggingResult"/>.
/// The whole command must fit the 1 MiB IPC frame; send a large set of files in several commands. Safe to send twice.
/// Answered with a <see cref="CommandResult"/>: <see cref="CommandOutcome.Accepted"/> once every path was tried; <see cref="CommandOutcome.Rejected"/> when nothing could be stored, in which case the command can be sent again;
/// <see cref="CommandOutcome.ValidationError"/> when it names no file, or a path, tag, text or category is missing.
/// </summary>
/// <param name="RequestId">Chosen by the caller, new for every command; it reads the result.</param>
/// <param name="Files">The files and the tags of each.</param>
/// <example>
/// <code>
/// await client.SendAsync(new TagFiles(requestId, [new FileToTag("/home/ada/Pictures/Jane_Doe_1.jpg", [new TagName("Jane Doe", "People")])]), cancellationToken);
/// </code>
/// </example>
public sealed record TagFiles(Guid RequestId, IReadOnlyList<FileToTag> Files) : ICommand;
