using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoManager.Duplicates;

/// <summary>Which sets of near duplicates to read.</summary>
internal enum SimilarKind
{
    /// <summary>Photos that look alike, such as a resized or edited copy: pHashes within <see cref="SimilaritySettings.Threshold"/> bits.</summary>
    Similar,

    /// <summary>Shots of a burst: the same camera, taken within <see cref="SimilaritySettings.BurstSeconds"/> of each other, pHashes within <see cref="SimilaritySettings.BurstThreshold"/> bits.</summary>
    Burst
}

/// <summary>How alike photos must be to form a set, kept in the photo index database.</summary>
/// <param name="Threshold">The most pHash bits, of 64, two similar photos differ in: 0 to <see cref="HammingIndex.MaxDistance"/>.</param>
/// <param name="BurstThreshold">The most pHash bits, of 64, two shots of a burst differ in: 0 to 64; looser than <paramref name="Threshold"/>, as the subject moves between shots.</param>
/// <param name="BurstSeconds">The most seconds between two shots of a burst: 0 to 60.</param>
internal sealed record SimilaritySettings(int Threshold, int BurstThreshold, int BurstSeconds)
{
    /// <summary>8 bits for similar photos, 16 bits and 3 seconds for bursts.</summary>
    public static SimilaritySettings Default { get; } = new(PerceptualHash.DefaultSimilarityThreshold, 16, 3);

    /// <summary>
    /// Whether two photos <paramref name="distance"/> pHash bits apart are shots of one burst: the same camera make and model, both recorded, both dates read from the photo
    /// (not estimated from the file) and at most <see cref="BurstSeconds"/> apart. A photo without a camera make or model is never part of a burst.
    /// </summary>
    public bool IsBurst(Photo first, Photo second, int distance)
        => distance <= BurstThreshold && HasCamera(first) && first.CameraMake == second.CameraMake && first.CameraModel == second.CameraModel
           && first is { DateTakenEstimated: false, DateTaken: { } firstTaken } && second is { DateTakenEstimated: false, DateTaken: { } secondTaken }
           && (firstTaken - secondTaken).Duration() <= TimeSpan.FromSeconds(BurstSeconds);

    /// <summary>Whether the photo records the camera's make and model.</summary>
    public static bool HasCamera(Photo photo) => !string.IsNullOrWhiteSpace(photo.CameraMake) && !string.IsNullOrWhiteSpace(photo.CameraModel);
}

/// <summary>Where a set of near duplicates sorts. Pass the last set's key to <see cref="SimilarPhotos.PageAsync"/> for the next page.</summary>
/// <param name="WastedBytes">The space the set takes beyond its largest photo: the total size less the largest size.</param>
/// <param name="FirstItemId">The item id of the set's first photo, which breaks ties.</param>
internal sealed record SimilarSetKey(long WastedBytes, Guid FirstItemId);

/// <summary>Photos alike enough to review together. Exact copies of one photo show once here; they are reviewed as exact duplicates.</summary>
/// <param name="Key">Where the set sorts and the wasted space.</param>
/// <param name="Photos">One photo per distinct content, oldest taken first, then by absolute path.</param>
internal sealed record SimilarSet(SimilarSetKey Key, IReadOnlyList<Photo> Photos)
{
    /// <summary>Whether the photos sit in more than one account.</summary>
    public bool SpansAccounts => Photos.Select(photo => photo.AccountId).Distinct().Skip(1).Any();
}

/// <summary>The totals over every set of one kind.</summary>
/// <param name="Sets">How many sets there are.</param>
/// <param name="RedundantPhotos">How many photos could go, keeping one per set.</param>
/// <param name="WastedBytes">The space the sets take beyond their largest photos.</param>
/// <param name="NotHashed">How many photos on disk are waiting for their perceptual hash, so are in no set yet.</param>
internal sealed record SimilarTotals(int Sets, long RedundantPhotos, long WastedBytes, long NotHashed);

/// <summary>What a refresh did.</summary>
/// <param name="Checked">How many new or changed photos it paired again.</param>
/// <param name="Pairs">How many pairs it found for them.</param>
internal sealed record SimilarityRefresh(int Checked, int Pairs);

/// <summary>
/// Finds similar photos and bursts in the photo index, across every account, and caches the pairs it finds in the <c>SimilarPairs</c> table.
/// A refresh pairs only the photos whose <see cref="Photo.PairsFound"/> is clear: new, changed, or every photo after the settings change.
/// Similar pairs are found through a <see cref="HammingIndex"/>; burst pairs by comparing each shot with the same camera's shots taken around it.
/// Reading merges the pairs into sets (union-find). Exact copies (the same size and local hash, or the same absolute path) count as one photo,
/// so exact duplicates are never a set here; a pair that is a burst is a burst only, not also similar.
/// </summary>
/// <param name="database">The photo index database.</param>
internal sealed class SimilarPhotos(PhotoDatabase database)
{
    private const string ThresholdKey = "Similarity:Threshold";
    private const string BurstThresholdKey = "Similarity:BurstThreshold";
    private const string BurstSecondsKey = "Similarity:BurstSeconds";

    private const string DeleteStalePairsSql = """
        DELETE FROM SimilarPairs
        WHERE FirstItemId IN (SELECT ItemId FROM Photos WHERE PairsFound = 0) OR SecondItemId IN (SELECT ItemId FROM Photos WHERE PairsFound = 0)
           OR NOT EXISTS (SELECT 1 FROM Photos WHERE ItemId = FirstItemId) OR NOT EXISTS (SELECT 1 FROM Photos WHERE ItemId = SecondItemId)
        """;

    /// <summary>The settings in force: those saved, else <see cref="SimilaritySettings.Default"/>.</summary>
    /// <returns>The settings; or why the photo index could not be read.</returns>
    public Task<Result<SimilaritySettings, string>> SettingsAsync(CancellationToken cancellationToken) => database.ReadAsync(LoadSettingsAsync, cancellationToken);

    /// <summary>Saves the settings; when they change, every photo is paired again at the next <see cref="RefreshAsync"/>.</summary>
    /// <param name="settings">The new settings.</param>
    /// <returns>The settings saved; or why they are out of range or could not be saved.</returns>
    public Task<Result<SimilaritySettings, string>> SaveSettingsAsync(SimilaritySettings settings, CancellationToken cancellationToken)
    {
        if (settings.Threshold is < 0 or > HammingIndex.MaxDistance) return Task.FromResult<Result<SimilaritySettings, string>>($"The similarity threshold must be 0 to {HammingIndex.MaxDistance} bits.");
        if (settings.BurstThreshold is < 0 or > 64) return Task.FromResult<Result<SimilaritySettings, string>>("The burst threshold must be 0 to 64 bits.");
        if (settings.BurstSeconds is < 0 or > 60) return Task.FromResult<Result<SimilaritySettings, string>>("The burst window must be 0 to 60 seconds.");

        return database.ReadAsync(async (context, token) =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            if (await LoadSettingsAsync(context, token) == settings) return settings;

            var saved = await context.Settings.Where(setting => setting.Key.StartsWith("Similarity:")).ToDictionaryAsync(setting => setting.Key, token);
            foreach (var (key, value) in new[] { (ThresholdKey, settings.Threshold), (BurstThresholdKey, settings.BurstThreshold), (BurstSecondsKey, settings.BurstSeconds) })
            {
                if (!saved.TryGetValue(key, out var setting)) setting = context.Settings.Add(new PhotoIndexSetting { Key = key }).Entity;
                setting.Value = value.ToString(CultureInfo.InvariantCulture);
            }

            _ = await context.SaveChangesAsync(token);
            _ = await context.SimilarPairs.ExecuteDeleteAsync(token);
            _ = await context.Photos.Where(photo => photo.PairsFound).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.PairsFound, false), token);
            await transaction.CommitAsync(token);

            return settings;
        }, cancellationToken);
    }

    /// <summary>
    /// Pairs every photo whose pairs are not up to date, drops the pairs of changed and removed photos, and marks the photos done; nothing else is read when nothing changed.
    /// Runs in one write transaction, so the sync and the workers wait for it rather than change a photo half way.
    /// </summary>
    /// <returns>How many photos were paired and how many pairs were found; or why the photo index could not be read or written.</returns>
    public Task<Result<SimilarityRefresh, string>> RefreshAsync(CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            _ = await context.Database.ExecuteSqlRawAsync(DeleteStalePairsSql, token);
            var stale = await context.Photos.CountAsync(photo => !photo.PairsFound, token);
            if (stale == 0)
            {
                await transaction.CommitAsync(token);

                return new SimilarityRefresh(0, 0);
            }

            var settings = await LoadSettingsAsync(context, token);
            var photos = await context.Photos.AsNoTracking()
                .Where(photo => photo.LocalPath != null && photo.PerceptualHashState == ProcessingState.Done && photo.PHash != null)
                .Select(photo => new Photo
                {
                    ItemId = photo.ItemId, PHash = photo.PHash, PairsFound = photo.PairsFound, CameraMake = photo.CameraMake, CameraModel = photo.CameraModel,
                    DateTaken = photo.DateTaken, DateTakenEstimated = photo.DateTakenEstimated
                })
                .ToListAsync(token);
            var pairs = FindPairs(photos, settings);
            context.SimilarPairs.AddRange(pairs);
            _ = await context.SaveChangesAsync(token);
            _ = await context.Photos.Where(photo => !photo.PairsFound).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.PairsFound, true), token);
            await transaction.CommitAsync(token);

            return new SimilarityRefresh(stale, pairs.Count);
        }, cancellationToken);

    /// <summary>The totals over every set of one kind, and how many photos are waiting for their perceptual hash.</summary>
    /// <param name="kind">Similar photos or bursts.</param>
    /// <returns>The totals; or why the photo index could not be read.</returns>
    public Task<Result<SimilarTotals, string>> TotalsAsync(SimilarKind kind, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var sets = await SetsAsync(context, kind, token);
            var notHashed = await context.Photos.Where(photo => photo.LocalPath != null && photo.PerceptualHashState == ProcessingState.Pending)
                .Select(photo => photo.LocalPath).Distinct().LongCountAsync(token);

            return new SimilarTotals(sets.Count, sets.Sum(set => (long)set.Photos.Count - 1), sets.Sum(set => set.Key.WastedBytes), notHashed);
        }, cancellationToken);

    /// <summary>One page of sets of one kind, most wasted space first, then by the first photo's item id.</summary>
    /// <param name="kind">Similar photos or bursts.</param>
    /// <param name="after">The last set of the previous page; <see langword="null"/> for the first page.</param>
    /// <param name="take">The most sets to return.</param>
    /// <returns>The sets with their photos, fewer than <paramref name="take"/> on the last page; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<SimilarSet>, string>> PageAsync(SimilarKind kind, SimilarSetKey? after, int take, CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<SimilarSet>>(async (context, token) =>
            [.. (await SetsAsync(context, kind, token))
                .Where(set => after is null || set.Key.WastedBytes < after.WastedBytes || (set.Key.WastedBytes == after.WastedBytes && set.Key.FirstItemId.CompareTo(after.FirstItemId) > 0))
                .Take(take)], cancellationToken);

    private static async Task<SimilaritySettings> LoadSettingsAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        var saved = await context.Settings.AsNoTracking().Where(setting => setting.Key.StartsWith("Similarity:")).ToDictionaryAsync(setting => setting.Key, setting => setting.Value, cancellationToken);
        int Read(string key, int fallback) => saved.TryGetValue(key, out var value) && int.TryParse(value, CultureInfo.InvariantCulture, out var number) ? number : fallback;

        var fallback = SimilaritySettings.Default;

        return new SimilaritySettings(Read(ThresholdKey, fallback.Threshold), Read(BurstThresholdKey, fallback.BurstThreshold), Read(BurstSecondsKey, fallback.BurstSeconds));
    }

    // Pairs each stale photo with every hashed photo; a pair of two stale photos is kept once, from the later one in the list.
    private static List<SimilarPair> FindPairs(List<Photo> photos, SimilaritySettings settings)
    {
        var pairs = new List<SimilarPair>();
        void Add(int number, int other, int distance)
        {
            if (!photos[other].PairsFound && other > number) return;

            var (first, second) = (photos[number].ItemId, photos[other].ItemId);
            pairs.Add(first.CompareTo(second) < 0 ? new SimilarPair { FirstItemId = first, SecondItemId = second, Distance = distance } : new SimilarPair { FirstItemId = second, SecondItemId = first, Distance = distance });
        }

        var index = new HammingIndex([.. photos.Select(photo => photo.PHash!.Value)]);
        // The searches run in parallel; their pairs are added in order afterwards.
        var similar = new IEnumerable<(int Index, int Distance)>[photos.Count];
        _ = Parallel.For(0, photos.Count, number => similar[number] = photos[number].PairsFound ? [] : index.Near(number, settings.Threshold));
        for (var number = 0; number < photos.Count; number++)
        {
            foreach (var (other, distance) in similar[number]) Add(number, other, distance);
        }

        // Shots further apart than the similarity threshold are looked for only among the same camera's shots taken around the same time.
        var shots = Enumerable.Range(0, photos.Count).Where(number => SimilaritySettings.HasCamera(photos[number]) && photos[number] is { DateTakenEstimated: false, DateTaken: not null })
            .OrderBy(number => photos[number].CameraMake, StringComparer.Ordinal).ThenBy(number => photos[number].CameraModel, StringComparer.Ordinal).ThenBy(number => photos[number].DateTaken)
            .ToList();
        for (var at = 0; at < shots.Count; at++)
        {
            var number = shots[at];
            if (photos[number].PairsFound) continue;

            foreach (var step in new[] { -1, 1 })
            {
                for (var near = at + step; near >= 0 && near < shots.Count; near += step)
                {
                    var other = shots[near];
                    if (photos[other].CameraMake != photos[number].CameraMake || photos[other].CameraModel != photos[number].CameraModel
                        || (photos[other].DateTaken!.Value - photos[number].DateTaken!.Value).Duration() > TimeSpan.FromSeconds(settings.BurstSeconds)) break;

                    var distance = PerceptualHash.Distance(photos[number].PHash!.Value, photos[other].PHash!.Value);
                    if (distance > settings.Threshold && settings.IsBurst(photos[number], photos[other], distance)) Add(number, other, distance);
                }
            }
        }

        return pairs;
    }

    // shortcut: the sets are merged from the stored pairs on every read, which takes milliseconds for tens of thousands of pairs; cache them if reads get slow.
    private static async Task<List<SimilarSet>> SetsAsync(PhotoIndexDbContext context, SimilarKind kind, CancellationToken cancellationToken)
    {
        var settings = await LoadSettingsAsync(context, cancellationToken);
        var pairs = await (from pair in context.SimilarPairs
                           join first in context.Photos on pair.FirstItemId equals first.ItemId
                           join second in context.Photos on pair.SecondItemId equals second.ItemId
                           where first.LocalPath != null && second.LocalPath != null
                           select new { pair.Distance, First = first, Second = second }).AsNoTracking().ToListAsync(cancellationToken);

        // One node per distinct content; the photo shown for it is the one at the first absolute path.
        var nodes = new Dictionary<string, int>(StringComparer.Ordinal);
        var shown = new List<Photo>();
        var parents = new List<int>();
        int Node(Photo photo)
        {
            var content = photo.LocalHash is null ? photo.LocalPath! : $"{photo.Size}:{photo.LocalHash}";
            if (nodes.TryGetValue(content, out var node))
            {
                if (string.CompareOrdinal(photo.LocalPath, shown[node].LocalPath) < 0) shown[node] = photo;

                return node;
            }

            nodes[content] = shown.Count;
            shown.Add(photo);
            parents.Add(shown.Count - 1);

            return shown.Count - 1;
        }

        int Root(int node)
        {
            while (parents[node] != node) node = parents[node] = parents[parents[node]];

            return node;
        }

        foreach (var pair in pairs)
        {
            var burst = settings.IsBurst(pair.First, pair.Second, pair.Distance);
            if (kind == SimilarKind.Burst ? !burst : burst || pair.Distance > settings.Threshold) continue;

            var (first, second) = (Root(Node(pair.First)), Root(Node(pair.Second)));
            if (first != second) parents[first] = second;
        }

        return [.. Enumerable.Range(0, shown.Count).GroupBy(Root).Where(set => set.Skip(1).Any())
            .Select(set =>
            {
                var members = set.Select(node => shown[node]).OrderBy(photo => photo.DateTaken).ThenBy(photo => photo.LocalPath, StringComparer.Ordinal).ToList();

                return new SimilarSet(new SimilarSetKey(members.Sum(photo => photo.Size) - members.Max(photo => photo.Size), members[0].ItemId), members);
            })
            .OrderByDescending(set => set.Key.WastedBytes).ThenBy(set => set.Key.FirstItemId)];
    }
}
