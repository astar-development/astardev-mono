using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Computes the content hash the local scan stores for a file, so a caller outside the engine can check a file still holds what was recorded.</summary>
public static class LocalContentHash
{
    /// <summary>Reads the whole file and computes its QuickXorHash.</summary>
    /// <param name="fullPath">The absolute path of the file.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The hash, or none when the file is gone or cannot be read.</returns>
    public static async Task<Option<ContentFingerprint>> ComputeAsync(string fullPath, CancellationToken cancellationToken)
    {
        try
        {
            return Option.Some(await PhysicalLocalFileSystem.HashAsync(fullPath, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Option.None<ContentFingerprint>();
        }
    }
}
