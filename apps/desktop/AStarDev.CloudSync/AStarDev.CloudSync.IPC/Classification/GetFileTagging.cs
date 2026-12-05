namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon what happened to each path of the <see cref="TagFilesByPath"/> sent under <paramref name="TaggingId"/>, once it was accepted. The daemon keeps the latest tagging only.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when it no longer holds that tagging.
/// </summary>
/// <param name="TaggingId">The id the tagging was sent under.</param>
public sealed record GetFileTagging(Guid TaggingId) : IQuery<FileTaggingView>;
