using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.People;

/// <summary>
/// Keeps CloudSync's <c>People</c> category in step with the named people, every interval: each photo with a named person's face gets the name as a term,
/// with <see cref="TagFilesByPath"/>. A rename, a face split off or marked as not a person, or an ignored person removes the name with <see cref="UntagFilesByPath"/>.
/// Only changes are sent; a photo whose file CloudSync does not know yet stays pending, and when CloudSync refuses or is down, the next interval tries again.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="create">Creates a new, unconnected IPC client.</param>
/// <param name="interval">How long between runs.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="logger">Receives counts and failures, never names or paths.</param>
internal sealed class PersonTagSender(PhotoDatabase database, Func<IIpcClient> create, TimeSpan interval, TimeProvider time, ILogger<PersonTagSender> logger) : BackgroundService
{
    /// <summary>CloudSync's category for people's names.</summary>
    public const string Category = "People";

    /// <summary>How many photos are sent together.</summary>
    public const int BatchSize = 200;

    /// <summary>Sends the changes since the last run, if any.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (await database.MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated)
        {
            PeopleLog.TagsFailed(logger, notMigrated.Error);
            return;
        }

        var changes = await ChangesAsync(cancellationToken);
        if (changes is Fail<List<Change>, string> unread)
        {
            PeopleLog.TagsFailed(logger, unread.Error);
            return;
        }

        var pending = ((Ok<List<Change>, string>)changes).Value;
        if (pending.Count == 0) return;

        if (await DaemonConnection.OpenAsync(create, cancellationToken) is not Ok<IIpcClient, IpcError> { Value: var client })
        {
            PeopleLog.TagsDaemonUnavailable(logger);
            return;
        }

        await using (client)
        {
            var (sent, notYetKnown) = (0, 0);
            foreach (var batch in pending.Chunk(BatchSize))
            {
                var untagged = await FileTagging.SendAsync(client, batch.Select(change => new PathTags(change.Path, Tags(change.Remove))), untag: true, cancellationToken);
                var tagged = untagged is Ok<HashSet<string>, string>
                    ? await FileTagging.SendAsync(client, batch.Select(change => new PathTags(change.Path, Tags(change.Add))), untag: false, cancellationToken)
                    : untagged;
                if (tagged is Fail<HashSet<string>, string> failed)
                {
                    PeopleLog.TagsFailed(logger, failed.Error);
                    return;
                }

                var unknown = ((Ok<HashSet<string>, string>)tagged).Value;
                await RecordAsync(batch, unknown, cancellationToken);
                (sent, notYetKnown) = (sent + batch.Count(change => !unknown.Contains(change.Path)), notYetKnown + batch.Count(change => unknown.Contains(change.Path)));
            }

            PeopleLog.TagsSent(logger, sent, notYetKnown);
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

    private static List<PathTag> Tags(IEnumerable<string> names) => [.. names.Select(name => new PathTag(name, Category))];

    // shortcut: reads every named face and every sent name at once, fine for tens of thousands of faces; page by photo when libraries grow far beyond that.
    private Task<Result<List<Change>, string>> ChangesAsync(CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var photos = context.Photos.AsNoTracking().Where(photo => photo.LocalPath != null);
            var wanted = await context.Faces.AsNoTracking()
                .Join(context.People.AsNoTracking().Where(person => person.Name != null && !person.Ignored), face => face.PersonId, person => person.Id, (face, person) => new { face.ItemId, person.Name })
                .Join(photos, tag => tag.ItemId, photo => photo.ItemId, (tag, photo) => new { tag.ItemId, Path = photo.LocalPath!, Name = tag.Name! })
                .Distinct().Select(tag => new Named(tag.ItemId, tag.Path, tag.Name)).ToListAsync(token);
            var had = await context.PersonTags.AsNoTracking().Join(photos, tag => tag.ItemId, photo => photo.ItemId, (tag, photo) => new Named(tag.ItemId, photo.LocalPath!, tag.Name))
                .ToListAsync(token);

            var add = wanted.Except(had).ToLookup(tag => tag.ItemId);
            var remove = had.Except(wanted).ToLookup(tag => tag.ItemId);

            return add.Select(photo => photo.Key).Union(remove.Select(photo => photo.Key)).Order()
                .Select(itemId => new Change(itemId, (add[itemId].FirstOrDefault() ?? remove[itemId].First()).Path, [.. add[itemId].Select(tag => tag.Name)], [.. remove[itemId].Select(tag => tag.Name)]))
                .ToList();
        }, cancellationToken);

    // A name removed is gone from CloudSync whether it knew the file or not; a name added is recorded only once CloudSync tagged the file.
    private async Task RecordAsync(IEnumerable<Change> batch, HashSet<string> unknown, CancellationToken cancellationToken)
    {
        await using var context = database.CreateContext();
        foreach (var change in batch)
        {
            context.PersonTags.RemoveRange(change.Remove.Select(name => new PersonTag { ItemId = change.ItemId, Name = name }));
            if (!unknown.Contains(change.Path)) context.PersonTags.AddRange(change.Add.Select(name => new PersonTag { ItemId = change.ItemId, Name = name }));
        }

        _ = await context.SaveChangesAsync(cancellationToken);
    }

    private sealed record Named(Guid ItemId, string Path, string Name);

    private sealed record Change(Guid ItemId, string Path, IReadOnlyList<string> Add, IReadOnlyList<string> Remove);
}
