using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Wallpaper;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Duplicates;

/// <summary>What became of one copy the user chose to remove.</summary>
internal enum RemovalOutcome
{
    /// <summary>It is in the trash and gone from its folder.</summary>
    Removed,

    /// <summary>Not moved: a file of its set no longer holds the same bytes as the copy to keep.</summary>
    Changed,

    /// <summary>Not moved: a file of its set is missing.</summary>
    Missing,

    /// <summary>Not moved: a file of its set is a link, or the copy to keep under another path.</summary>
    Link,

    /// <summary>Not moved: a file of its set could not be read, or the trash refused it.</summary>
    Failed
}

/// <summary>What became of one copy.</summary>
/// <param name="Path">The copy's absolute path.</param>
/// <param name="Outcome">Whether it was moved, or why not.</param>
/// <param name="Detail">For a set left alone, the path of the file that caused it; for <see cref="RemovalOutcome.Failed"/>, the reason; empty when moved.</param>
internal sealed record RemovalResult(string Path, RemovalOutcome Outcome, string Detail);

/// <summary>The copies to remove from one set of exact duplicates.</summary>
/// <param name="Keeper">The absolute path of the copy to keep.</param>
/// <param name="Copies">The absolute paths of the copies to remove.</param>
internal sealed record SetRemoval(string Keeper, IReadOnlyList<string> Copies);

/// <summary>
/// Moves chosen exact duplicates to the desktop trash with <c>gio trash</c>, which uses the trash of the drive that holds the file; nothing is ever deleted for good.
/// Before a set is touched, each of its chosen copies is compared byte for byte with the copy to keep; one that differs, is missing or is a link leaves the whole set alone.
/// CloudSync is not told: it sees the files go, as for any local deletion, and deletes them from the cloud.
/// </summary>
/// <param name="runner">Runs <c>gio</c> and <c>stat</c>, each argument passed whole.</param>
/// <param name="logger">Logs counts, never a path.</param>
/// <param name="trashTool">The tool that moves files to the trash; tests pass a stand-in.</param>
internal sealed class DuplicateRemover(IProcessRunner runner, ILogger<DuplicateRemover> logger, string trashTool = "gio")
{
    private const int BufferSize = 1024 * 1024;

    /// <summary>Whether this machine has a trash to move files to: Linux with the <c>gio</c> tool.</summary>
    public bool CanTrash => OperatingSystem.IsLinux()
        && (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Any(folder => File.Exists(Path.Combine(folder, trashTool)));

    /// <summary>Checks and moves each set in turn; a set or a file that fails does not stop the others.</summary>
    /// <param name="sets">The copies to remove, by set.</param>
    /// <returns>What became of each copy, in the order given.</returns>
    public async Task<IReadOnlyList<RemovalResult>> RemoveAsync(IReadOnlyList<SetRemoval> sets, CancellationToken cancellationToken)
    {
        var results = new List<RemovalResult>();
        foreach (var set in sets)
        {
            // Comparing large files takes a while, so each file must still look as it did before when its turn to move comes.
            var stamps = set.Copies.Append(set.Keeper).Distinct(StringComparer.Ordinal).ToDictionary(path => path, Stamp, StringComparer.Ordinal);
            if (await ProblemAsync(set, cancellationToken) is { } problem)
            {
                results.AddRange(set.Copies.Select(copy => problem with { Path = copy }));
                continue;
            }

            foreach (var copy in set.Copies) results.Add(await TrashAsync(set.Keeper, copy, stamps, cancellationToken));
        }

        var moved = results.Count(result => result.Outcome == RemovalOutcome.Removed);
        DuplicateLog.CopiesRemoved(logger, moved, results.Count - moved);

        return results;
    }

    /// <summary>Why nothing in the set may be moved; <see langword="null"/> when every chosen copy matches the copy to keep.</summary>
    private async Task<RemovalResult?> ProblemAsync(SetRemoval set, CancellationToken cancellationToken)
    {
        foreach (var path in set.Copies.Prepend(set.Keeper))
        {
            var file = new FileInfo(path);
            if (file.LinkTarget is not null) return new(path, RemovalOutcome.Link, path);
            if (!file.Exists) return new(path, RemovalOutcome.Missing, path);
        }

        foreach (var copy in set.Copies)
        {
            var compared = await SameFileAsync(set.Keeper, copy, cancellationToken) switch
            {
                Ok<bool, string> { Value: true } => new RemovalResult(copy, RemovalOutcome.Link, copy),
                Ok<bool, string> => (await Try.RunAsync(token => SameBytesAsync(set.Keeper, copy, token), cancellationToken).ToResultAsync(exception => exception.Message))
                    .Match(same => same ? null : new RemovalResult(copy, RemovalOutcome.Changed, copy), reason => new RemovalResult(copy, RemovalOutcome.Failed, reason)),
                Fail<bool, string> failed => new RemovalResult(copy, RemovalOutcome.Failed, failed.Error),
                _ => throw new InvalidOperationException("Unexpected result type.")
            };
            if (compared is not null) return compared;
        }

        return null;
    }

    // One file can have two paths, through a linked folder, a bind mount or a hard link: trashing the "copy" could then take the only one. The device and inode tell.
    private async Task<Result<bool, string>> SameFileAsync(string keeper, string copy, CancellationToken cancellationToken)
        => (await runner.ReadAsync("stat", ["--format=%d:%i", "--", keeper, copy], cancellationToken)).Bind(output
            => output.Split('\n', StringSplitOptions.RemoveEmptyEntries) is [var first, var second]
                ? Result.Success<bool, string>(first == second)
                : Result.Failure<bool, string>("stat did not describe both files."));

    private static async Task<bool> SameBytesAsync(string keeper, string copy, CancellationToken cancellationToken)
    {
        await using var first = Open(keeper);
        await using var second = Open(copy);
        if (first.Length != second.Length) return false;

        var (left, right) = (new byte[BufferSize], new byte[BufferSize]);
        while (true)
        {
            var read = await first.ReadAtLeastAsync(left, BufferSize, throwOnEndOfStream: false, cancellationToken);
            if (read != await second.ReadAtLeastAsync(right, BufferSize, throwOnEndOfStream: false, cancellationToken)) return false;
            if (read == 0) return true;
            if (!left.AsSpan(0, read).SequenceEqual(right.AsSpan(0, read))) return false;
        }
    }

    private static (long Length, DateTime Modified) Stamp(string path) => new FileInfo(path) is { Exists: true } file ? (file.Length, file.LastWriteTimeUtc) : default;

    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 0, FileOptions.Asynchronous | FileOptions.SequentialScan);

    private async Task<RemovalResult> TrashAsync(string keeper, string copy, Dictionary<string, (long, DateTime)> stamps, CancellationToken cancellationToken)
    {
        foreach (var path in new[] { keeper, copy })
        {
            if (!File.Exists(path)) return new(copy, RemovalOutcome.Missing, path);
            if (Stamp(path) != stamps[path]) return new(copy, RemovalOutcome.Changed, path);
        }

        // Trust the disk, not the exit code: a file still in place was not trashed.
        return (await runner.RunAsync(trashTool, ["trash", "--", copy], cancellationToken)).Match(
            _ => File.Exists(copy) ? new RemovalResult(copy, RemovalOutcome.Failed, "The file is still in place after moving it to the trash.") : new RemovalResult(copy, RemovalOutcome.Removed, string.Empty),
            reason => new RemovalResult(copy, RemovalOutcome.Failed, reason));
    }
}

/// <summary>The duplicate review's log messages. Counts only: no path.</summary>
internal static partial class DuplicateLog
{
    [LoggerMessage(EventId = 241, Level = LogLevel.Information, Message = "Exact duplicates moved to the trash: {Moved}; left in place: {Left}")]
    public static partial void CopiesRemoved(ILogger logger, int moved, int left);
}
