namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for one page of the files, across all accounts, that match every filter. The daemon filters, orders and pages, because the files are far more than one message may hold.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when the files cannot be read. The name and term come from the user, so <see cref="ToString"/> is redacted.
/// </summary>
/// <param name="Name">Every word of this, split at white space, must appear in the file name in any order, ignoring case and accents. Empty matches every name; the daemon reads at most 255 characters.</param>
/// <param name="LargerThan">The size in bytes must be greater than this; <see langword="null"/> for no lower bound.</param>
/// <param name="SmallerThan">The size in bytes must be less than this; <see langword="null"/> for no upper bound.</param>
/// <param name="TermIds">The file must be linked to at least one of these terms, as in <see cref="SearchTermView.Id"/>, in each category they belong to: any term within a category, every category. Empty matches every file.</param>
/// <param name="Sort">What the files are ordered by.</param>
/// <param name="Descending"><see langword="true"/> to reverse the order. Files with no category stay last when ordered by category.</param>
/// <param name="Skip">How many matching files to skip, in the chosen order. Zero or more.</param>
/// <param name="Take">The most files to return. At least one; the daemon returns at most 100.</param>
/// <param name="Term">The file must be linked to an active classification term whose text holds this as whole words, ignoring case and accents. Empty matches every file; the daemon reads at most 255 characters.</param>
/// <param name="AccountId">Only the files of this account; <see langword="null"/> for every account.</param>
/// <param name="ModifiedFrom">The file must have been modified at or after this time; <see langword="null"/> for no lower bound. The modified time is the local one when the file is on disk, otherwise the provider's.</param>
/// <param name="ModifiedBefore">The file must have been modified before this time; <see langword="null"/> for no upper bound.</param>
/// <param name="ImagesOnly"><see langword="true"/> for only files whose extension marks them as images, as <see cref="GetFileStatistics.ImagesOnly"/> counts them.</param>
/// <param name="IncludeFolders"><see langword="true"/> to also look for the words of <paramref name="Name"/> in the folders of the file's path.</param>
/// <param name="TermInsideWords"><see langword="true"/> to let <paramref name="Term"/> match inside a word of a term, so "red" matches "Fred".</param>
/// <example>
/// <code>
/// var page = await client.QueryAsync(new SearchFiles("holiday", null, 1048576, [], FileSearchOrder.Size, true, 0, 100), cancellationToken);
/// </code>
/// </example>
public sealed record SearchFiles(string Name, long? LargerThan, long? SmallerThan, IReadOnlyList<Guid> TermIds, FileSearchOrder Sort = FileSearchOrder.Name, bool Descending = false, int Skip = 0, int Take = 100, string Term = "",
    Guid? AccountId = null, DateTimeOffset? ModifiedFrom = null, DateTimeOffset? ModifiedBefore = null, bool ImagesOnly = false, bool IncludeFolders = false, bool TermInsideWords = false) : IQuery<FileSearchView>
{
    /// <summary>Returns a redacted form, because the name and term come from the user.</summary>
    public override string ToString() => "SearchFiles(redacted)";
}
