using System.Buffers;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary><see cref="ILocalFileStore"/> over the real disk. Every exception the disk raises, such as access denied or a file locked by another process, becomes a <see cref="Permanent"/> failure, so the operation dead-letters and the queue goes on. A failure reading the incoming stream, such as a dropped connection, is <see cref="Transient"/> so the operation retries.</summary>
internal sealed class PhysicalLocalFileStore : ILocalFileStore
{
    private const int BufferSize = 81920;
    private const int WriteBufferSize = 1024 * 1024;

    /// <summary>The ending of the hidden file a download is written to before it is moved over its target, so the watcher and the scan can ignore it.</summary>
    internal const string TemporarySuffix = ".cloudsync-tmp";

    /// <inheritdoc/>
    public bool Exists(string root, RelativePath path) => Resolve(root, path).Match(File.Exists, () => false);

    /// <inheritdoc/>
    public Result<Stream, ProviderError> OpenRead(string root, RelativePath path)
        => Inside(root, path).Bind(full => Try.Run<Stream>(() => new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true)).ToResult(ToFailure));

    /// <inheritdoc/>
    public Task<Result<Unit, ProviderError>> WriteAsync(string root, RelativePath path, Stream content, DateTimeOffset modifiedUtc, CancellationToken cancellationToken)
        => Inside(root, path).BindAsync(target => WriteInsideAsync(target, content, modifiedUtc, cancellationToken));

    /// <inheritdoc/>
    public Result<Unit, ProviderError> Move(string root, RelativePath from, RelativePath to)
        => Inside(root, from).Bind(source => Inside(root, to).Bind(target => FolderOf(target).Bind(folder => Try.Run(() => MoveFile(source, target, folder)).ToResult(ToFailure))));

    /// <inheritdoc/>
    public Task<Result<Unit, ProviderError>> DeleteAsync(string root, RelativePath path, KnownSnapshot expected, CancellationToken cancellationToken)
        => Inside(root, path).BindAsync(full => Try.RunAsync(token => DeleteUnchangedAsync(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar), full, expected, token), cancellationToken).ToResultAsync(ToFailure).BindAsync(deleted => Task.FromResult(deleted)));

    /// <inheritdoc/>
    public Result<Unit, ProviderError> RemoveEmptyFolder(string root, RelativePath path)
        => Try.Run(() => RemoveIfEmpty(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(root, path.Value))))).ToResult(ToFailure);

    private static Option<string> Resolve(string root, RelativePath path)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(fullRoot, path.Value));

        return full.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? Option.Some(full) : Option.None<string>();
    }

    private static Result<string, ProviderError> Inside(string root, RelativePath path)
        => Resolve(root, path).Match(
            Result<string, ProviderError> (full) => new Ok<string, ProviderError>(full),
            () => new Fail<string, ProviderError>(new Permanent($"'{path.Value}' is outside the sync root. See {ErrorLinks.For(SyncEngineErrorCodes.PathOutsideRoot)}")));

    private static Result<string, ProviderError> FolderOf(string full)
        => Option.FromNullable(Path.GetDirectoryName(full)).Match(
            Result<string, ProviderError> (folder) => new Ok<string, ProviderError>(folder),
            () => new Fail<string, ProviderError>(new Permanent($"'{full}' has no folder.")));

    private static Task<Result<Unit, ProviderError>> WriteInsideAsync(string target, Stream content, DateTimeOffset modifiedUtc, CancellationToken cancellationToken)
        => FolderOf(target).BindAsync(folder => Try.RunAsync(token => ReplaceAsync(target, folder, content, modifiedUtc, token), cancellationToken).ToResultAsync(ToFailure).BindAsync(written => Task.FromResult(written)));

    private static async Task<Result<Unit, ProviderError>> ReplaceAsync(string target, string folder, Stream content, DateTimeOffset modifiedUtc, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(folder);
        var temporary = Path.Combine(folder, $".{Guid.NewGuid():N}{TemporarySuffix}");

        try
        {
            Result<Unit, ProviderError> copied;
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0, useAsync: true))
                copied = await CopyAsync(content, output, cancellationToken).ConfigureAwait(false);

            if (copied is not Ok<Unit, ProviderError>) return copied;

            File.SetLastWriteTimeUtc(temporary, modifiedUtc.UtcDateTime);
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        return new Ok<Unit, ProviderError>(Unit.Instance);
    }

    private static async Task<Result<Unit, ProviderError>> CopyAsync(Stream source, Stream destination, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(WriteBufferSize);

        try
        {
            return await FillAndWriteAsync(source, destination, buffer, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async Task<Result<Unit, ProviderError>> FillAndWriteAsync(Stream source, Stream destination, byte[] buffer, CancellationToken cancellationToken)
    {
        var filled = 0;

        while (true)
        {
            var read = await Try.RunAsync(token => source.ReadAsync(buffer.AsMemory(filled), token).AsTask(), cancellationToken).ConfigureAwait(false);

            switch (read.ToResult(exception => (ProviderError)new Transient(exception.Message)))
            {
                case Fail<int, ProviderError> fail:
                    return new Fail<Unit, ProviderError>(fail.Error);
                case Ok<int, ProviderError> { Value: 0 }:
                    await destination.WriteAsync(buffer.AsMemory(0, filled), cancellationToken).ConfigureAwait(false);
                    return new Ok<Unit, ProviderError>(Unit.Instance);
                case Ok<int, ProviderError> ok:
                    filled += ok.Value;
                    if (filled < buffer.Length) break;
                    await destination.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
                    filled = 0;
                    break;
            }
        }
    }

    private static Unit MoveFile(string from, string to, string folder)
    {
        if (!File.Exists(from) && File.Exists(to)) return Unit.Instance;

        Directory.CreateDirectory(folder);
        File.Move(from, to, overwrite: false);

        return Unit.Instance;
    }

    private static async Task<Result<Unit, ProviderError>> DeleteUnchangedAsync(string root, string full, KnownSnapshot expected, CancellationToken cancellationToken)
    {
        if (!File.Exists(full)) return new Ok<Unit, ProviderError>(Unit.Instance);
        if (IsReachedThroughLink(root, full)) return Kept(full, "it is reached through a symbolic link");
        if (!await HoldsAsync(full, expected, cancellationToken).ConfigureAwait(false)) return Kept(full, "it has changed");

        // shortcut: a write landing between the check and the delete is lost; closing that needs a move aside before the check.
        File.Delete(full);

        return new Ok<Unit, ProviderError>(Unit.Instance);
    }

    private static Unit RemoveIfEmpty(string root, string full)
    {
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !Directory.Exists(full) || IsReachedThroughLink(root, full) || Directory.EnumerateFileSystemEntries(full).Any()) return Unit.Instance;

        // shortcut: a folder swapped for a link between the check and the removal loses that link, never its target; closing that needs rmdir relative to an open parent.
        Directory.Delete(full, recursive: false);

        return Unit.Instance;
    }

    private static bool IsReachedThroughLink(string root, string full)
    {
        for (var current = full; current is not null && current.Length > root.Length; current = Path.GetDirectoryName(current))
        {
            if (new FileInfo(current).LinkTarget is not null) return true;
        }

        return false;
    }

    private static async Task<bool> HoldsAsync(string full, KnownSnapshot expected, CancellationToken cancellationToken)
    {
        if (expected.Fingerprint is { } fingerprint) return await PhysicalLocalFileSystem.HashAsync(full, cancellationToken).ConfigureAwait(false) == fingerprint;

        var file = new FileInfo(full);

        return file.Length == expected.Size && ModifiedTimes.Same(new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero), expected.ModifiedUtc);
    }

    private static Fail<Unit, ProviderError> Kept(string full, string reason) => new(new Permanent($"'{full}' was not deleted because {reason}."));

    private static ProviderError ToFailure(Exception exception) => new Permanent(exception.Message);
}
