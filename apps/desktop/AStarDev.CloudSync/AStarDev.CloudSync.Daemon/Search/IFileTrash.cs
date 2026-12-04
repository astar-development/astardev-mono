using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Moves a file to the desktop trash, from where the user can restore it. Never deletes a file permanently.</summary>
internal interface IFileTrash
{
    /// <summary>Whether files can be trashed on this machine, or why not.</summary>
    DuplicateRemovalSupport Support { get; }

    /// <summary>Moves the file to the trash of the drive that holds it.</summary>
    /// <param name="fullPath">The absolute path of the file.</param>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success once the file has left its folder, or <see cref="TrashFailed"/> with the reason, in which case the file stays where it was.</returns>
    Task<Result<Unit, TrashFailed>> TrashAsync(string fullPath, CancellationToken cancellationToken);
}
