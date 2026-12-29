namespace AStarDev.CloudSync.IPC;

/// <summary>The folders under one remote folder, answering <see cref="GetRemoteFolders"/>.</summary>
/// <param name="Total">How many subfolders, and files when asked for, the folder holds in all, so a caller can ask for the next page.</param>
/// <param name="Folders">This page of the subfolders, then the files when <see cref="GetRemoteFolders.IncludeFiles"/> is set, each sorted by name ignoring case. Empty when there is nothing to list or the page is past the end.</param>
public sealed record RemoteFoldersView(int Total, IReadOnlyList<RemoteFolderView> Folders);
