using System.Text.Json;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.CloudSync;

/// <summary>
/// Sends the queued tags to the CloudSync Daemon with <see cref="TagFilesByPath"/>, then reads <see cref="GetFileTagging"/>: a tagged or out-of-scope
/// file leaves the queue, a file the Daemon has not recorded yet stays for the next try, and a file gone from disk leaves without being sent.
/// When the Daemon is down nothing changes, so the queue waits.
/// </summary>
/// <param name="store">The queue.</param>
/// <param name="clients">Creates an IPC client for each try.</param>
/// <param name="logger">Records counts only, never paths.</param>
internal sealed class PendingTagSender(IPendingTagStore store, Func<IIpcClient> clients, ILogger<PendingTagSender> logger)
{
    /// <summary>A quarter of the 1 MiB IPC frame, leaving room for the envelope and JSON escaping.</summary>
    public const int MaxBatchBytes = 256 * 1024;

    /// <summary>Tries once to send every queued file. Failures are logged and leave the queue as it was.</summary>
    public async Task SendAsync(CancellationToken cancellationToken)
    {
        var loaded = await store.LoadPendingTagsAsync(cancellationToken);
        if (loaded is Fail<IReadOnlyList<PendingTag>, ScraperError> unread)
        {
            CloudSyncLog.QueueFailed(logger, unread.Error.Reason);
            return;
        }

        var byPresence = ((Ok<IReadOnlyList<PendingTag>, ScraperError>)loaded).Value
            .GroupBy(tag => tag.LocalPath, StringComparer.Ordinal)
            .Select(file => new PathTags(file.Key, [.. file.Select(tag => new PathTag(tag.TagText, tag.CategoryName)).Distinct()]))
            .ToLookup(file => File.Exists(file.Path));
        string[] gone = [.. byPresence[false].Select(file => file.Path)];
        if (gone.Length > 0 && await RemoveAsync(gone, cancellationToken)) CloudSyncLog.GoneDropped(logger, gone.Length);

        List<PathTags> files = [.. byPresence[true]];
        if (files.Count == 0) return;

        if (await DaemonConnection.OpenAsync(clients, cancellationToken) is not Ok<IIpcClient, IpcError> { Value: var client })
        {
            CloudSyncLog.DaemonUnavailable(logger, files.Count);
            return;
        }

        await using (client)
        {
            foreach (var batch in Batches(files, MaxBatchBytes))
            {
                if (!await SendBatchAsync(client, batch, cancellationToken)) return;
            }
        }
    }

    /// <summary>Splits <paramref name="files"/>, in order, into batches whose JSON stays within <paramref name="maxBytes"/>; a larger file goes alone.</summary>
    internal static IEnumerable<IReadOnlyList<PathTags>> Batches(IEnumerable<PathTags> files, int maxBytes)
    {
        List<PathTags> batch = [];
        var size = 0;
        foreach (var file in files)
        {
            var fileSize = JsonSerializer.SerializeToUtf8Bytes(file).Length;
            if (batch.Count > 0 && size + fileSize > maxBytes)
            {
                yield return batch;
                batch = [];
                size = 0;
            }

            batch.Add(file);
            size += fileSize;
        }

        if (batch.Count > 0) yield return batch;
    }

    /// <returns>Whether the next batch should be tried.</returns>
    private async Task<bool> SendBatchAsync(IIpcClient client, IReadOnlyList<PathTags> batch, CancellationToken cancellationToken)
    {
        var taggingId = Guid.NewGuid();
        var sent = await client.SendAsync(new TagFilesByPath(taggingId, batch), cancellationToken);
        if (sent is not Ok<CommandResult, IpcError> { Value.Outcome: CommandOutcome.Accepted })
        {
            CloudSyncLog.BatchRefused(logger, batch.Count);
            return false;
        }

        if (await client.QueryAsync(new GetFileTagging(taggingId), cancellationToken) is not Ok<FileTaggingView, IpcError> { Value: var tagging })
        {
            CloudSyncLog.BatchRefused(logger, batch.Count);
            return false;
        }

        string[] done = [.. tagging.Files.Where(file => file.Outcome != PathTaggingOutcome.NotYetKnown).Select(file => file.Path)];
        if (done.Length > 0 && !await RemoveAsync(done, cancellationToken)) return false;

        CloudSyncLog.BatchSent(logger, Count(tagging, PathTaggingOutcome.Tagged), Count(tagging, PathTaggingOutcome.NotYetKnown), Count(tagging, PathTaggingOutcome.OutsideScope));

        return true;
    }

    private async Task<bool> RemoveAsync(IReadOnlyCollection<string> paths, CancellationToken cancellationToken)
    {
        if (await store.RemovePendingTagsAsync(paths, cancellationToken) is not Fail<Unit, ScraperError> failure) return true;

        CloudSyncLog.QueueFailed(logger, failure.Error.Reason);
        return false;
    }

    private static int Count(FileTaggingView tagging, PathTaggingOutcome outcome) => tagging.Files.Count(file => file.Outcome == outcome);
}
