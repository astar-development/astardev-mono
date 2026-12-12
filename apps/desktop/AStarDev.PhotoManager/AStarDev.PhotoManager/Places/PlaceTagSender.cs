using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.Places;

/// <summary>
/// Sends each photo's country and town to CloudSync as terms of its <see cref="Category"/> category, so CloudSync's search and the photo search find, say, "Spain" photos.
/// Only changes are sent: a photo is pending while its <see cref="Photo.Country"/> or <see cref="Photo.Town"/> differs from what was last sent.
/// A place no longer true is removed with <see cref="UntagFilesByPath"/> first, then a new one is added with <see cref="TagFilesByPath"/>.
/// A photo whose file CloudSync does not know yet stays pending; when CloudSync refuses or is down, the run stops and the next interval tries again.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="create">Creates a new, unconnected IPC client.</param>
/// <param name="interval">How long between runs.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="logger">Receives counts and failures, never paths or places.</param>
internal sealed class PlaceTagSender(PhotoDatabase database, Func<IIpcClient> create, TimeSpan interval, TimeProvider time, ILogger<PlaceTagSender> logger) : BackgroundService
{
    /// <summary>CloudSync's category for places; CloudSync matches it ignoring case.</summary>
    public const string Category = "Place";

    /// <summary>How many photos one command carries; well within the 1 MiB IPC frame.</summary>
    public const int BatchSize = 200;

    /// <summary>Sends every pending photo's place changes once.</summary>
    /// <returns>A task that completes when nothing is left to send or a send failed. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (await database.MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated)
        {
            PlaceTagLog.Failed(logger, notMigrated.Error);
            return;
        }

        var batch = await PendingAsync(null, cancellationToken);
        if (batch.Count == 0) return;

        if (await DaemonConnection.OpenAsync(create, cancellationToken) is not Ok<IIpcClient, IpcError> { Value: var client })
        {
            PlaceTagLog.DaemonUnavailable(logger);
            return;
        }

        await using (client)
        {
            var (done, notYetKnown) = (0, 0);
            while (batch.Count > 0)
            {
                var outcome = await SendAsync(client, batch, cancellationToken);
                if (outcome is Fail<IReadOnlyList<Pending>, string> failed)
                {
                    PlaceTagLog.Failed(logger, failed.Error);
                    return;
                }

                var sent = ((Ok<IReadOnlyList<Pending>, string>)outcome).Value;

                await MarkSentAsync(sent, cancellationToken);
                (done, notYetKnown) = (done + sent.Count, notYetKnown + batch.Count - sent.Count);
                batch = await PendingAsync(batch[^1].ItemId, cancellationToken);
            }

            PlaceTagLog.Sent(logger, done, notYetKnown);
        }
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval, time);
        try
        {
            do
            {
                await RunAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    private async Task<List<Pending>> PendingAsync(Guid? after, CancellationToken cancellationToken)
    {
        await using var context = database.CreateContext();
        var photos = context.Photos.AsNoTracking().Where(photo => photo.LocalPath != null && (photo.Country != photo.TaggedCountry || photo.Town != photo.TaggedTown));
        if (after is { } itemId) photos = photos.Where(photo => photo.ItemId.CompareTo(itemId) > 0);

        return await photos.OrderBy(photo => photo.ItemId).Take(BatchSize)
            .Select(photo => new Pending(photo.ItemId, photo.LocalPath!, photo.Town, photo.Country, photo.TaggedTown, photo.TaggedCountry)).ToListAsync(cancellationToken);
    }

    // Untags first, then tags, so a name that is both removed and added in one change ends up tagged.
    private static async Task<Result<IReadOnlyList<Pending>, string>> SendAsync(IIpcClient client, IReadOnlyList<Pending> batch, CancellationToken cancellationToken)
    {
        var untagged = await SendAsync(client, batch, pending => Tags(pending.TaggedCountry, pending.TaggedTown).Except(Tags(pending.Country, pending.Town)), id => new UntagFilesByPath(id.Id, id.Files), cancellationToken);
        if (untagged is not Ok<HashSet<string>, string> { Value: var notUntagged }) return new Fail<IReadOnlyList<Pending>, string>(((Fail<HashSet<string>, string>)untagged).Error);

        var tagged = await SendAsync(client, batch, pending => Tags(pending.Country, pending.Town).Except(Tags(pending.TaggedCountry, pending.TaggedTown)), id => new TagFilesByPath(id.Id, id.Files), cancellationToken);
        if (tagged is not Ok<HashSet<string>, string> { Value: var notTagged }) return new Fail<IReadOnlyList<Pending>, string>(((Fail<HashSet<string>, string>)tagged).Error);

        return new Ok<IReadOnlyList<Pending>, string>([.. batch.Where(pending => !notUntagged.Contains(pending.LocalPath) && !notTagged.Contains(pending.LocalPath))]);
    }

    /// <returns>The paths CloudSync does not know yet; or why the command failed.</returns>
    private static async Task<Result<HashSet<string>, string>> SendAsync(
        IIpcClient client, IReadOnlyList<Pending> batch, Func<Pending, IEnumerable<PathTag>> tags, Func<(Guid Id, IReadOnlyList<PathTags> Files), ICommand> command, CancellationToken cancellationToken)
    {
        List<PathTags> files = [.. batch.Select(pending => new PathTags(pending.LocalPath, [.. tags(pending)])).Where(file => file.Tags.Count > 0)];
        if (files.Count == 0) return new Ok<HashSet<string>, string>([]);

        var id = Guid.NewGuid();
        var sent = await client.SendAsync(command((id, files)), cancellationToken);
        if (sent is not Ok<CommandResult, IpcError> { Value.Outcome: CommandOutcome.Accepted }) return new Fail<HashSet<string>, string>(Reason(sent));

        return await client.QueryAsync(new GetFileTagging(id), cancellationToken) switch
        {
            Ok<FileTaggingView, IpcError> view => new Ok<HashSet<string>, string>([.. view.Value.Files.Where(file => file.Outcome == PathTaggingOutcome.NotYetKnown).Select(file => file.Path)]),
            Fail<FileTaggingView, IpcError> failed => new Fail<HashSet<string>, string>(Describe(failed.Error)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private static string Reason(Result<CommandResult, IpcError> sent)
        => sent switch
        {
            Ok<CommandResult, IpcError> answered => $"{answered.Value.Outcome}: {answered.Value.Message}",
            Fail<CommandResult, IpcError> failed => Describe(failed.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private static string Describe(IpcError error) => error is HandlerFailed failed ? failed.Message : error.GetType().Name;

    private static IEnumerable<PathTag> Tags(string? country, string? town)
        => new[] { country, town }.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase).Select(name => new PathTag(name!, Category));

    // Records what was sent, not the photo's current place: a change made meanwhile stays pending.
    private async Task MarkSentAsync(IReadOnlyList<Pending> sent, CancellationToken cancellationToken)
    {
        var bySent = sent.ToDictionary(pending => pending.ItemId);
        var ids = bySent.Keys.ToList();
        await using var context = database.CreateContext();
        foreach (var photo in await context.Photos.Where(photo => ids.Contains(photo.ItemId)).ToListAsync(cancellationToken))
        {
            (photo.TaggedCountry, photo.TaggedTown) = (bySent[photo.ItemId].Country, bySent[photo.ItemId].Town);
        }

        _ = await context.SaveChangesAsync(cancellationToken);
    }

    private sealed record Pending(Guid ItemId, string LocalPath, string? Town, string? Country, string? TaggedTown, string? TaggedCountry);
}
