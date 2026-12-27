namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for the categories and one page of the terms left from when CloudSync classified files, in a fixed order, so the photo and file manager can copy them once.
/// Fails with <see cref="HandlerFailed"/>: with the message of a request the daemon does not know when it holds no classifications, otherwise with one fit for display, in recovery mode or when the terms cannot be read.
/// </summary>
/// <param name="Skip">How many terms to skip. A negative value counts as zero.</param>
/// <param name="Take">The most terms to return. At least one; the daemon returns at most 500.</param>
/// <example>
/// <code>
/// var page = await client.QueryAsync(new GetClassificationTerms(Skip: 500, Take: 500), cancellationToken);
/// </code>
/// </example>
public sealed record GetClassificationTerms(int Skip = 0, int Take = 200) : IQuery<ClassificationTermsView>;
