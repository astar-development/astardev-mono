using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Ai;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.Tags;

/// <summary>
/// Tags photos by what they show and keeps CloudSync in step, every interval:
/// <list type="number">
/// <item>reads the <see cref="TagVocabulary"/> from CloudSync and embeds each label with CLIP's text encoder;</item>
/// <item>scores every photo with a CLIP embedding not yet scored against this vocabulary, keeping its best <see cref="PerCategory"/> labels per category from <see cref="Floor"/> up as <see cref="PhotoTag"/> rows;
/// a label's score is its confidence against the other labels of its category, counted only when its similarity reaches <see cref="MinimumSimilarity"/>;</item>
/// <item>sends the changes only: an accepted tag CloudSync does not have yet goes with <see cref="TagFilesByPath"/>, and one no longer accepted, because the threshold rose,
/// the user rejected it or ignored its term, is removed with <see cref="UntagFilesByPath"/>.</item>
/// </list>
/// A photo whose file CloudSync does not know yet stays pending; when CloudSync refuses or is down, the run stops and the next interval tries again.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="create">Creates a new, unconnected IPC client.</param>
/// <param name="loadText">Loads CLIP's text encoder, downloading it on first use.</param>
/// <param name="settings">The acceptance threshold.</param>
/// <param name="interval">How long between runs.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="logger">Receives counts and failures, never paths or tags.</param>
internal sealed class PhotoTagger(
    PhotoDatabase database,
    Func<IIpcClient> create,
    Func<CancellationToken, Task<Result<Func<string, float[]>, string>>> loadText,
    TagSettings settings,
    TimeSpan interval,
    TimeProvider time,
    ILogger<PhotoTagger> logger) : BackgroundService
{
    /// <summary>The lowest confidence kept, so lowering the threshold later finds tags without scoring again.</summary>
    public const float Floor = 0.2f;

    /// <summary>
    /// The lowest CLIP similarity a label needs before its confidence counts: below it nothing in its category fits the photo,
    /// so the best of a poor lot is not tagged. Calibrated on public photos, where right labels scored 0.24 to 0.29 and wrong ones mostly below 0.23.
    /// </summary>
    public const float MinimumSimilarity = 0.22f;

    /// <summary>CLIP's own logit scale, which turns similarities within a category into confidences that add up to one.</summary>
    public const float LogitScale = 100f;

    /// <summary>The most labels kept per category for one photo, so near-synonyms, such as many shades of blue, do not crowd out the rest.</summary>
    public const int PerCategory = 3;

    /// <summary>How many photos are scored, or sent, together.</summary>
    public const int BatchSize = 200;

    private readonly SemaphoreSlim running = new(1, 1);
    private readonly Dictionary<TagLabel, float[]> labelVectors = [];
    private Func<string, float[]>? text;

    /// <summary>Scores and sends once; a run already under way is waited for rather than doubled.</summary>
    /// <returns>A task that completes when the run is done or stopped by a failure. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await running.WaitAsync(cancellationToken);
        try
        {
            if (await RunOnceAsync(cancellationToken) is Fail<Unit, string> failed) TagLog.Failed(logger, failed.Error);
        }
        finally
        {
            _ = running.Release();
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

    private static bool Accepted(PhotoTag tag, float threshold) => tag.Score > 0 && (tag.Review == TagReview.Accepted || (tag.Review is null && tag.Score >= threshold));

    private async Task<Result<Unit, string>> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (await database.MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated) return notMigrated.Error;
        if (await DaemonConnection.OpenAsync(create, cancellationToken) is not Ok<IIpcClient, IpcError> { Value: var client })
        {
            TagLog.DaemonUnavailable(logger);
            return Unit.Instance;
        }

        await using (client)
        {
            var vocabulary = await TagVocabulary.ReadAsync(client, cancellationToken);
            if (vocabulary is Fail<IReadOnlyList<TagLabel>, string> unread) return unread.Error;

            var scored = await ScoreAsync(((Ok<IReadOnlyList<TagLabel>, string>)vocabulary).Value, cancellationToken);
            if (scored is Fail<int, string> notScored) return notScored.Error;

            var sent = await SendAsync(client, await settings.ThresholdAsync(cancellationToken), cancellationToken);
            if (sent is Fail<(int, int), string> notSent) return notSent.Error;

            var ((tagged, notYetKnown), photos) = (((Ok<(int, int), string>)sent).Value, ((Ok<int, string>)scored).Value);
            TagLog.Done(logger, photos, tagged, notYetKnown);

            return Unit.Instance;
        }
    }

    private async Task<Result<int, string>> ScoreAsync(IReadOnlyList<TagLabel> labels, CancellationToken cancellationToken)
    {
        var key = TagVocabulary.Key(labels);
        await using (var context = database.CreateContext())
        {
            if (!await context.Photos.AnyAsync(photo => photo.ClipState == ProcessingState.Done && photo.TagVocabulary != key, cancellationToken)) return 0;
        }

        if (text is null)
        {
            var loaded = await loadText(cancellationToken);
            if (loaded is Fail<Func<string, float[]>, string> failed) return failed.Error;

            text = ((Ok<Func<string, float[]>, string>)loaded).Value;
        }

        foreach (var label in labels.Where(label => !labelVectors.ContainsKey(label))) labelVectors[label] = text(label.Prompt);
        var vectors = labels.Select(label => labelVectors[label]).ToList();

        var photos = 0;
        while (true)
        {
            await using var context = database.CreateContext();
            var batch = await context.Photos.Where(photo => photo.ClipState == ProcessingState.Done && photo.TagVocabulary != key).OrderBy(photo => photo.ItemId).Take(BatchSize)
                .Join(context.PhotoEmbeddings, photo => photo.ItemId, embedding => embedding.ItemId, (photo, embedding) => new { Photo = photo, embedding.Vector })
                .ToListAsync(cancellationToken);
            if (batch.Count == 0) return photos;

            var ids = batch.Select(row => row.Photo.ItemId).ToList();
            var existing = (await context.PhotoTags.Where(tag => ids.Contains(tag.ItemId)).ToListAsync(cancellationToken)).ToLookup(tag => tag.ItemId);
            foreach (var row in batch)
            {
                Merge(context, row.Photo.ItemId, Best(Embedding.FromBytes(row.Vector), labels, vectors), existing[row.Photo.ItemId]);
                row.Photo.TagVocabulary = key;
                row.Photo.ScreenshotChecked = false;
            }

            _ = await context.SaveChangesAsync(cancellationToken);
            photos += batch.Count;
        }
    }

    private static Dictionary<TagLabel, float> Best(float[] photo, IReadOnlyList<TagLabel> labels, IReadOnlyList<float[]> vectors)
        => labels.Select((label, index) => (Label: label, Similarity: Embedding.Similarity(photo, vectors[index])))
            .GroupBy(scored => scored.Label.Category)
            .SelectMany(Confidences)
            .ToDictionary(scored => scored.Label, scored => scored.Confidence);

    private static IEnumerable<(TagLabel Label, float Confidence)> Confidences(IEnumerable<(TagLabel Label, float Similarity)> category)
    {
        var labels = category.ToList();
        var best = labels.Max(scored => scored.Similarity);
        var total = labels.Sum(scored => MathF.Exp(LogitScale * (scored.Similarity - best)));

        return labels.Where(scored => scored.Similarity >= MinimumSimilarity)
            .Select(scored => (scored.Label, Confidence: MathF.Exp(LogitScale * (scored.Similarity - best)) / total))
            .Where(scored => scored.Confidence >= Floor)
            .OrderByDescending(scored => scored.Confidence).Take(PerCategory);
    }

    // Keeps the user's reviews and what CloudSync has: a tag no longer scored drops to 0, so it is removed from CloudSync before its row goes.
    private static void Merge(PhotoIndexDbContext context, Guid itemId, Dictionary<TagLabel, float> best, IEnumerable<PhotoTag> existing)
    {
        foreach (var tag in existing)
        {
            var label = new TagLabel(tag.Category, tag.Term);
            if (best.Remove(label, out var score)) tag.Score = score;
            else if (tag.Sent || tag.Review is not null) tag.Score = 0;
            else _ = context.PhotoTags.Remove(tag);
        }

        context.PhotoTags.AddRange(best.Select(pair => new PhotoTag { ItemId = itemId, Category = pair.Key.Category, Term = pair.Key.Term, Score = pair.Value }));
    }

    private async Task<Result<(int Tagged, int NotYetKnown), string>> SendAsync(IIpcClient client, float threshold, CancellationToken cancellationToken)
    {
        var (tagged, notYetKnown) = (0, 0);
        var after = Guid.Empty;
        while (true)
        {
            await using var context = database.CreateContext();
            var photos = await context.PhotoTags
                .Where(tag => tag.ItemId.CompareTo(after) > 0)
                .Where(tag => tag.Score > 0 && (tag.Review == TagReview.Accepted || (tag.Review == null && tag.Score >= threshold)) ? !tag.Sent : tag.Sent)
                .Select(tag => tag.ItemId).Distinct().OrderBy(itemId => itemId).Take(BatchSize).ToListAsync(cancellationToken);
            if (photos.Count == 0) return (tagged, notYetKnown);

            after = photos[^1];
            var paths = await context.Photos.Where(photo => photos.Contains(photo.ItemId) && photo.LocalPath != null).ToDictionaryAsync(photo => photo.ItemId, photo => photo.LocalPath!, cancellationToken);
            var tags = (await context.PhotoTags.Where(tag => photos.Contains(tag.ItemId)).ToListAsync(cancellationToken)).Where(tag => paths.ContainsKey(tag.ItemId)).ToList();
            var (adding, removing) = (tags.Where(tag => Accepted(tag, threshold) && !tag.Sent).ToList(), tags.Where(tag => !Accepted(tag, threshold) && tag.Sent).ToList());

            // Untags first, then tags, as the place tags do.
            var untagged = await FileTagging.SendAsync(client, Files(removing, paths), untag: true, cancellationToken);
            if (untagged is Fail<HashSet<string>, string> notUntagged) return notUntagged.Error;

            var added = await FileTagging.SendAsync(client, Files(adding, paths), untag: false, cancellationToken);
            if (added is Fail<HashSet<string>, string> notAdded) return notAdded.Error;

            var unknown = ((Ok<HashSet<string>, string>)untagged).Value.Union(((Ok<HashSet<string>, string>)added).Value).ToHashSet();
            foreach (var tag in removing.Concat(adding).Where(tag => !unknown.Contains(paths[tag.ItemId]))) tag.Sent = !tag.Sent;

            context.PhotoTags.RemoveRange(tags.Where(tag => !tag.Sent && tag.Review is null && tag.Score < Floor));
            _ = await context.SaveChangesAsync(cancellationToken);
            (tagged, notYetKnown) = (tagged + photos.Count(photo => paths.TryGetValue(photo, out var path) && !unknown.Contains(path)), notYetKnown + unknown.Count);
        }
    }

    private static IEnumerable<PathTags> Files(IEnumerable<PhotoTag> tags, IReadOnlyDictionary<Guid, string> paths)
        => tags.GroupBy(tag => tag.ItemId).Select(photo => new PathTags(paths[photo.Key], [.. photo.Select(tag => new PathTag(tag.Term, tag.Category))]));
}
