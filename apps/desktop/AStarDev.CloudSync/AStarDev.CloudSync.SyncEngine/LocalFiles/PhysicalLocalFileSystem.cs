using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary><see cref="ILocalFileSystem"/> over the real disk, watching with <see cref="FileSystemWatcher"/>. The filesystem identity comes from the <see cref="ILocalIdentityReader"/>, so <see cref="LocalFile.Identity"/> is none where the reader has none.</summary>
internal sealed class PhysicalLocalFileSystem(ILocalIdentityReader identityReader) : ILocalFileSystem
{
    private const int HashBufferSize = 81920;
    private const int WatcherBufferSize = 65536;
    private const string RedactedRoot = "<local root>";

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<LocalFile>, LocalObservationError>> ListFilesAsync(string root, RelativePath subtree, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(root)) return new Fail<IReadOnlyList<LocalFile>, LocalObservationError>(new FileSystemFailed("The local root does not exist."));

        var outcome = await Try.RunAsync(token => Task.Run(() => List(root, subtree, token), token), cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(exception => ToFailure(root, exception));
    }

    /// <inheritdoc/>
    public async Task<Result<ContentFingerprint, LocalObservationError>> FingerprintAsync(string root, RelativePath path, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(token => HashAsync(Path.Combine(root, path.Value), token), cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(exception => ToFailure(root, exception));
    }

    /// <inheritdoc/>
    /// <remarks>Created, changed and deleted raise <see cref="Touched"/> for the path; renamed raises it for the old and the new path; a download's temporary file (<see cref="PhysicalLocalFileStore.TemporarySuffix"/>) raises nothing, so a finished download is reported once, at its final path; the
    /// watcher's error event, which is how a full buffer is reported, raises <see cref="Overflowed"/>.</remarks>
    public Result<IDisposable, LocalObservationError> Watch(string root, Action<LocalFileEvent> onEvent)
        => Try.Run<IDisposable>(() => Start(root, onEvent)).ToResult(exception => ToFailure(root, exception));

    private IReadOnlyList<LocalFile> List(string root, RelativePath subtree, CancellationToken cancellationToken)
    {
        var full = string.IsNullOrEmpty(subtree.Value) ? root : Path.Combine(root, subtree.Value);
        if (File.Exists(full)) return [.. Listable([new FileInfo(full)], root)];
        if (!Directory.Exists(full)) return [];

        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };

        return [.. Listable(new DirectoryInfo(full).EnumerateFiles("*", options).Select(file => Checked(file, cancellationToken)), root)];
    }

    private IEnumerable<LocalFile> Listable(IEnumerable<FileInfo> files, string root)
        => files.Where(file => !file.Attributes.HasFlag(FileAttributes.ReparsePoint) && !IsDownloadInProgress(file.FullName)).Select(file => Describe(root, file));

    private static FileInfo Checked(FileInfo file, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return file;
    }

    private LocalFile Describe(string root, FileInfo file)
        => new(ToRelative(root, file.FullName), file.Length, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero), identityReader.Read(file.FullName));

    private static bool IsDownloadInProgress(string fullPath) => fullPath.EndsWith(PhysicalLocalFileStore.TemporarySuffix, StringComparison.Ordinal);

    private static void Report(string root, string fullPath, Action<LocalFileEvent> onEvent)
    {
        if (!IsDownloadInProgress(fullPath)) onEvent(new Touched(ToRelative(root, fullPath)));
    }

    private static RelativePath ToRelative(string root, string fullPath) => new(Path.GetRelativePath(root, fullPath).Replace(Path.DirectorySeparatorChar, '/'));

    internal static async Task<ContentFingerprint> HashAsync(string fullPath, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, HashBufferSize, useAsync: true);
        var hash = new QuickXorHash();
        var buffer = new byte[HashBufferSize];
        int read;

        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0) hash.Append(buffer.AsSpan(0, read));

        return hash.Finish();
    }

    private static FileSystemWatcher Start(string root, Action<LocalFileEvent> onEvent)
    {
        var watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true,
            InternalBufferSize = WatcherBufferSize,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        watcher.Created += (_, args) => Report(root, args.FullPath, onEvent);
        watcher.Changed += (_, args) => Report(root, args.FullPath, onEvent);
        watcher.Deleted += (_, args) => Report(root, args.FullPath, onEvent);
        watcher.Renamed += (_, args) =>
        {
            Report(root, args.OldFullPath, onEvent);
            Report(root, args.FullPath, onEvent);
        };
        watcher.Error += (_, _) => onEvent(new Overflowed());
        watcher.EnableRaisingEvents = true;

        return watcher;
    }

    private static LocalObservationError ToFailure(string root, Exception exception) => new FileSystemFailed(exception.Message.Replace(root, RedactedRoot, StringComparison.Ordinal));
}
