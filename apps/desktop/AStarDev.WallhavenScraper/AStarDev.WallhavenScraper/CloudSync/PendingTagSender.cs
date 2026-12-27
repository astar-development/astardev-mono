using System.Text.Json;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Contracts;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.CloudSync;

/// <summary>
/// Sends the queued tags to the photo and file manager with <see cref="TagFiles"/>, then reads <see cref="GetTaggingResult"/>: a tagged file or one outside every
/// synced folder leaves the queue, a file the photo and file manager does not know yet stays for the next try, and a file gone from disk leaves without being sent.
/// When the photo and file manager is closed nothing changes, so the queue waits.
/// </summary>
/// <param name="store">The queue.</param>
/// <param name="clients">Creates a client of the photo and file manager, not of the CloudSync Daemon, for each try.</param>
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
            .Select(file => new FileToTag(file.Key, [.. file.Select(tag => new TagName(tag.TagText, tag.CategoryName)).Distinct()]))
            .ToLookup(file => File.Exists(file.Path));
        string[] gone = [.. byPresence[false].Select(file => file.Path)];
        if (gone.Length > 0 && await RemoveAsync(gone, cancellationToken)) CloudSyncLog.GoneDropped(logger, gone.Length);

        List<FileToTag> files = [.. byPresence[true]];
        if (files.Count == 0) return;

        await using var client = clients();
        if (await client.ConnectAsync(cancellationToken) is Fail<Unit, IpcError>)
        {
            CloudSyncLog.PhotoManagerUnavailable(logger, files.Count);
            return;
        }

        foreach (var batch in Batches(files, MaxBatchBytes))
        {
            if (!await SendBatchAsync(client, batch, cancellationToken)) return;
        }
    }

    /// <summary>Splits <paramref name="files"/>, in order, into batches whose JSON stays within <paramref name="maxBytes"/>; a larger file goes alone.</summary>
    internal static IEnumerable<IReadOnlyList<FileToTag>> Batches(IEnumerable<FileToTag> files, int maxBytes)
    {
        List<FileToTag> batch = [];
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
    private async Task<bool> SendBatchAsync(IIpcClient client, IReadOnlyList<FileToTag> batch, CancellationToken cancellationToken)
    {
        var requestId = Guid.NewGuid();
        var sent = await client.SendAsync(new TagFiles(requestId, batch), cancellationToken);
        if (sent is not Ok<CommandResult, IpcError> { Value.Outcome: CommandOutcome.Accepted })
        {
            CloudSyncLog.BatchRefused(logger, batch.Count);

            // Only this batch is wrong, so it must not hold up the others.
            return sent is Ok<CommandResult, IpcError> { Value.Outcome: CommandOutcome.ValidationError };
        }

        if (await client.QueryAsync(new GetTaggingResult(requestId), cancellationToken) is not Ok<TaggingResult, IpcError> { Value: var tagging })
        {
            CloudSyncLog.BatchRefused(logger, batch.Count);
            return false;
        }

        string[] done = [.. tagging.Files.Where(file => file.Outcome != TaggingOutcome.NotYetKnown).Select(file => file.Path)];
        if (done.Length > 0 && !await RemoveAsync(done, cancellationToken)) return false;

        CloudSyncLog.BatchSent(logger, Count(tagging, TaggingOutcome.Tagged), Count(tagging, TaggingOutcome.NotYetKnown), Count(tagging, TaggingOutcome.Outside));

        return true;
    }

    private async Task<bool> RemoveAsync(IReadOnlyCollection<string> paths, CancellationToken cancellationToken)
    {
        if (await store.RemovePendingTagsAsync(paths, cancellationToken) is not Fail<Unit, ScraperError> failure) return true;

        CloudSyncLog.QueueFailed(logger, failure.Error.Reason);
        return false;
    }

    private static int Count(TaggingResult tagging, TaggingOutcome outcome) => tagging.Files.Count(file => file.Outcome == outcome);
}
