namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for one page of the image files of every account, in item id order, so a client such as the photo and file manager can keep its own index of them.
/// The daemon decides from its extension whether a file is an image; <see cref="ImageFileView.Kind"/> says what it decided. Folders and files stored neither on disk nor at the provider are left out.
/// Pages are read by item id, not by offset: pass the previous page's <see cref="ImageFilePage.NextAfterItemId"/> until it is <see langword="null"/>.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, in recovery mode or when the files cannot be read.
/// </summary>
/// <param name="AfterItemId">Start after this item; <see langword="null"/> starts at the first.</param>
/// <param name="SinceChange">Only list files changed after this change cursor, and the items removed after it; <see langword="null"/> lists every file.
/// Pass the <see cref="ImageFilePage.ChangeCursor"/> of the first page of the previous complete listing. It is an opaque number from the daemon, not a time.</param>
/// <param name="Take">The most entries, files and removed items together, to return. At least one; the daemon returns at most 1,000, and fewer when they would not fit one message.</param>
/// <param name="IncludeVideos">Also list the files whose extension is in <see cref="VideoExtensions.All"/>. A client that starts passing it needs one full listing to see the videos it was not sent before.</param>
/// <param name="IncludeOtherFiles">Also list every file that is neither an image nor a video. As with <paramref name="IncludeVideos"/>, a client that starts passing it needs one full listing.</param>
/// <example>
/// <code>
/// var page = await client.QueryAsync(new ListImageFiles(SinceChange: lastCursor), cancellationToken);
/// </code>
/// </example>
public sealed record ListImageFiles(Guid? AfterItemId = null, long? SinceChange = null, int Take = 1000, bool IncludeVideos = false, bool IncludeOtherFiles = false) : IQuery<ImageFilePage>;
