using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.People;

/// <summary>
/// Keeps the <c>People</c> category in step with the named people, every interval: each photo with a named person's face is tagged with the name.
/// A rename, a face split off or marked as not a person, or an ignored person removes the name.
/// Only changes are stored; when the tags cannot be stored, the next interval tries again.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="store">Stores the tags.</param>
/// <param name="ready">Holds the first run back until CloudSync's terms and tags are copied.</param>
/// <param name="interval">How long between runs.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="logger">Receives counts and failures, never names or paths.</param>
internal sealed class PersonTagSender(
    PhotoDatabase database, ClassificationStore store, ClassificationReady ready, TimeSpan interval, TimeProvider time, ILogger<PersonTagSender> logger) : BackgroundService
{
    /// <summary>The category for people's names.</summary>
    public const string Category = "People";

    /// <summary>How many photos are tagged together.</summary>
    public const int BatchSize = 200;

    /// <summary>Stores the changes since the last run, if any.</summary>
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

        foreach (var batch in pending.Chunk(BatchSize))
        {
            var stored = await store.ChangeTagsAsync([.. batch.Select(change => new ItemTerms(change.ItemId, Tags(change.Remove)))], [.. batch.Select(change => new ItemTerms(change.ItemId, Tags(change.Add)))], cancellationToken);
            if (stored is Fail<Unit, ClassificationError> failed)
            {
                PeopleLog.TagsFailed(logger, failed.Error.Reason.ToString());
                return;
            }

            await RecordAsync(batch, cancellationToken);
        }

        PeopleLog.TagsStored(logger, pending.Count);
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval, time);
        try
        {
            await ready.WaitAsync(stoppingToken);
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

    private static List<(string Category, string Text)> Tags(IEnumerable<string> names) => [.. names.Select(name => (Category, name))];

    // shortcut: reads every named face and every stored name at once, fine for tens of thousands of faces; page by photo when libraries grow far beyond that.
    private Task<Result<List<Change>, string>> ChangesAsync(CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var wanted = await context.Faces.AsNoTracking()
                .Join(context.People.AsNoTracking().Where(person => person.Name != null && !person.Ignored), face => face.PersonId, person => person.Id, (face, person) => new { face.ItemId, Name = person.Name! })
                .Where(tag => context.Photos.Any(photo => photo.ItemId == tag.ItemId)).Distinct().Select(tag => new Named(tag.ItemId, tag.Name)).ToListAsync(token);
            var had = await context.PersonTags.AsNoTracking().Select(tag => new Named(tag.ItemId, tag.Name)).ToListAsync(token);

            var add = wanted.Except(had).ToLookup(tag => tag.ItemId, tag => tag.Name);
            var remove = had.Except(wanted).ToLookup(tag => tag.ItemId, tag => tag.Name);

            return add.Select(photo => photo.Key).Union(remove.Select(photo => photo.Key)).Order().Select(itemId => new Change(itemId, [.. add[itemId]], [.. remove[itemId]])).ToList();
        }, cancellationToken);

    private async Task RecordAsync(IEnumerable<Change> batch, CancellationToken cancellationToken)
    {
        await using var context = database.CreateContext();
        foreach (var change in batch)
        {
            context.PersonTags.RemoveRange(change.Remove.Select(name => new PersonTag { ItemId = change.ItemId, Name = name }));
            context.PersonTags.AddRange(change.Add.Select(name => new PersonTag { ItemId = change.ItemId, Name = name }));
        }

        _ = await context.SaveChangesAsync(cancellationToken);
    }

    private sealed record Named(Guid ItemId, string Name);

    private sealed record Change(Guid ItemId, IReadOnlyList<string> Add, IReadOnlyList<string> Remove);
}
