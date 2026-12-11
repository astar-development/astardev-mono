namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for statistics about the stored files: how many there are, how many are new, and how they split by size, type and category.
/// Folders and files stored neither on disk nor at the provider are left out.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when the files cannot be read.
/// </summary>
/// <param name="AccountId">Only count the files of this account; <see langword="null"/> counts every account.</param>
/// <param name="ImagesOnly"><see langword="true"/> to count only files whose extension marks them as images, such as <c>jpg</c>, <c>png</c> or <c>heic</c>.</param>
/// <param name="LargestCount">How many of the largest files to list, from 0 to 100; a value outside that range is brought into it.</param>
/// <example>
/// <code>
/// var view = await client.QueryAsync(new GetFileStatistics(ImagesOnly: true), cancellationToken);
/// </code>
/// </example>
public sealed record GetFileStatistics(Guid? AccountId = null, bool ImagesOnly = false, int LargestCount = 20) : IQuery<FileStatisticsView>;
