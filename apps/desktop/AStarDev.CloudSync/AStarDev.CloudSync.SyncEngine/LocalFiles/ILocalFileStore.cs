using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>The local disk as executors change it: read, replace, move and delete files under a job's root. A port so executors can be tested without a disk. Failure is a <see cref="Permanent"/> value, never an exception; cancellation propagates.</summary>
internal interface ILocalFileStore
{
    /// <summary>Tells whether a regular file exists.</summary>
    /// <param name="root">Absolute path of the job's local root.</param>
    /// <param name="path">The file, relative to the root.</param>
    /// <returns><see langword="false"/> also when the path would leave the root.</returns>
    bool Exists(string root, RelativePath path);

    /// <summary>Opens a file for reading, sharing it with readers only.</summary>
    /// <param name="root">Absolute path of the job's local root.</param>
    /// <param name="path">The file, relative to the root.</param>
    /// <returns>A seekable stream the caller disposes, or <see cref="Permanent"/> when the file is missing, locked, access is denied, or the path leaves the root.</returns>
    Result<Stream, ProviderError> OpenRead(string root, RelativePath path);

    /// <summary>Writes content to a temporary file in the target folder, gives it the modified time, then moves it over the target in one step, so a reader sees the old file or the whole new one.</summary>
    /// <param name="root">Absolute path of the job's local root.</param>
    /// <param name="path">The file to create or replace, relative to the root. Missing folders are created.</param>
    /// <param name="content">The bytes to write; read to the end, not disposed.</param>
    /// <param name="modifiedUtc">The last-modified time the file gets.</param>
    /// <param name="cancellationToken">Cancelling abandons the write, removes the temporary file and leaves the target as it was.</param>
    /// <returns>The file as written, described and hashed before it was moved over the target, so a change made to the target afterwards is never mistaken for it; or <see cref="Permanent"/> when the disk refuses, and the target is then untouched and no temporary file is left.</returns>
    Task<Result<LocalSnapshot, ProviderError>> WriteAsync(string root, RelativePath path, Stream content, DateTimeOffset modifiedUtc, CancellationToken cancellationToken);

    /// <summary>Moves a file to a new path without replacing anything.</summary>
    /// <param name="root">Absolute path of the job's local root.</param>
    /// <param name="from">The file, relative to the root.</param>
    /// <param name="to">The new path, relative to the root. Missing folders are created.</param>
    /// <returns>Success, also when the file is already at the new path and nothing is left at the old one; or <see cref="Permanent"/> when the target is occupied, the file is locked or access is denied.</returns>
    Result<Unit, ProviderError> Move(string root, RelativePath from, RelativePath to);

    /// <summary>Moves a folder with everything in it, or one file, in one step, without replacing or merging anything.</summary>
    /// <param name="root">Absolute path of the job's local root.</param>
    /// <param name="from">The folder or file, relative to the root.</param>
    /// <param name="to">The new path, relative to the root. Missing folders above it are created.</param>
    /// <returns>Success, also when there is nothing at <paramref name="from"/>, so calling twice is safe; or <see cref="Permanent"/>, leaving both as they were, when the target is occupied, a path leaves the root or goes through a symbolic link, or the disk refuses.</returns>
    Result<Unit, ProviderError> MoveFolder(string root, RelativePath from, RelativePath to);

    /// <summary>Deletes a file only while it still holds the content the delete was decided on.</summary>
    /// <param name="root">Absolute path of the job's local root.</param>
    /// <param name="path">The file, relative to the root.</param>
    /// <param name="expected">The content that may be deleted: its fingerprint when it has one, otherwise its size and modified time. Its path is ignored.</param>
    /// <param name="cancellationToken">Cancelling before the delete leaves the file.</param>
    /// <returns>Success, also when the file is already gone, so calling twice is safe; or <see cref="Permanent"/>, leaving the file, when its content differs, it or a folder between it and the root is a symbolic link, it is locked, access is denied, or the path leaves the root.</returns>
    Task<Result<Unit, ProviderError>> DeleteAsync(string root, RelativePath path, KnownSnapshot expected, CancellationToken cancellationToken);

    /// <summary>Removes a folder only while it is empty. It never removes a file and never removes anything recursively.</summary>
    /// <param name="root">Absolute path of the job's local root.</param>
    /// <param name="path">The folder, relative to the root.</param>
    /// <returns>Success once there is nothing more to do: the folder was removed, or it is left alone because it is missing, holds anything (hidden files included), is not a folder, is the root, lies outside it, or is a symbolic link or reached through one. <see cref="Permanent"/> when the disk
    /// refuses, so it can be tried again.</returns>
    Result<Unit, ProviderError> RemoveEmptyFolder(string root, RelativePath path);
}
