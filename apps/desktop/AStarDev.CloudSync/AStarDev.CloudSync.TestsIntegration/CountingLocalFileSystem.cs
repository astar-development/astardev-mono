using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.TestsIntegration;

internal sealed class CountingLocalFileSystem : ILocalFileSystem
{
    private readonly PhysicalLocalFileSystem disk = new(new UnixLocalIdentityReader());

    public int Fingerprinted { get; private set; }

    public Task<Result<IReadOnlyList<LocalFile>, LocalObservationError>> ListFilesAsync(string root, RelativePath subtree, CancellationToken cancellationToken) => disk.ListFilesAsync(root, subtree, cancellationToken);

    public Task<Result<ContentFingerprint, LocalObservationError>> FingerprintAsync(string root, RelativePath path, CancellationToken cancellationToken)
    {
        Fingerprinted++;

        return disk.FingerprintAsync(root, path, cancellationToken);
    }

    public Result<IDisposable, LocalObservationError> Watch(string root, Action<LocalFileEvent> onEvent) => disk.Watch(root, onEvent);
}
