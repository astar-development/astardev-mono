using System.Diagnostics;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.Duplicates;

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
/// <param name="Checked">How many new or changed photos triggered the refresh.</param>
/// <param name="Pairs">How many matching pairs it found in the affected components.</param>
internal sealed record SimilarityRefresh(int Checked, long Pairs);

/// <summary>
/// Finds similar photos and bursts in the photo index, across every account, and caches a spanning forest of the pairs in the <c>SimilarPairs</c> table.
/// A refresh rebuilds components containing photos whose <see cref="Photo.PairsFound"/> is clear, or whose previous pairs are orphaned.
/// Similar pairs are found through a <see cref="HammingIndex"/>; burst pairs by comparing each shot with the same camera's shots taken around it.
/// Only edges that connect previously separate sets are stored, preserving the sets without materializing dense all-to-all groups.
/// Reading merges the pairs into sets (union-find). Exact copies (the same size and local hash, or the same absolute path) count as one photo,
/// so exact duplicates are never a set here; a pair that is a burst is a burst only, not also similar.
/// </summary>
/// <param name="database">The photo index database.</param>
internal sealed class SimilarPhotos(PhotoDatabase database, ILogger<SimilarPhotos>? logger = null)
{
    private const string ThresholdKey = "Similarity:Threshold";
    private const string BurstThresholdKey = "Similarity:BurstThreshold";
    private const string BurstSecondsKey = "Similarity:BurstSeconds";

    private readonly ILogger<SimilarPhotos> logger = logger ?? NullLogger<SimilarPhotos>.Instance;

    private const string DeleteStalePairsSql = """
        DELETE FROM SimilarPairs
        WHERE FirstItemId IN (SELECT ItemId FROM Photos WHERE PairsFound = 0 AND Kind <> 'Other') OR SecondItemId IN (SELECT ItemId FROM Photos WHERE PairsFound = 0 AND Kind <> 'Other')
           OR NOT EXISTS (SELECT 1 FROM Photos WHERE ItemId = FirstItemId AND Kind <> 'Other') OR NOT EXISTS (SELECT 1 FROM Photos WHERE ItemId = SecondItemId AND Kind <> 'Other')
        """;

    private const string AffectedPairItemsCteSql = """
        WITH RECURSIVE Affected(ItemId) AS (
            SELECT ItemId FROM Photos WHERE PairsFound = 0 AND Kind <> 'Other'
            UNION
            SELECT pair.FirstItemId FROM SimilarPairs AS pair WHERE NOT EXISTS (SELECT 1 FROM Photos WHERE ItemId = pair.FirstItemId AND Kind <> 'Other')
            UNION
            SELECT pair.SecondItemId FROM SimilarPairs AS pair WHERE NOT EXISTS (SELECT 1 FROM Photos WHERE ItemId = pair.SecondItemId AND Kind <> 'Other')
            UNION
            SELECT CASE WHEN pair.FirstItemId = affected.ItemId THEN pair.SecondItemId ELSE pair.FirstItemId END
            FROM Affected AS affected
            JOIN SimilarPairs AS pair ON pair.FirstItemId = affected.ItemId OR pair.SecondItemId = affected.ItemId
        )
        """;

    private const string LoadAffectedPairItemsSql = AffectedPairItemsCteSql + "SELECT ItemId AS Value FROM Affected";
    private const string MarkAffectedPairsStaleSql = AffectedPairItemsCteSql + "UPDATE Photos SET PairsFound = 0 WHERE ItemId IN (SELECT ItemId FROM Affected)";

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
    /// Rebuilds the components containing photos whose pairs are not up to date, drops stale and orphaned edges, and marks reprocessed photos done.
    /// Finds pairs before a deferred transaction, then checks the input snapshot and acquires the writer lock only to apply the result.
    /// </summary>
    /// <returns>How many photos triggered the refresh and how many pairs were found in affected components; or why the photo index could not be read or written.</returns>
    public Task<Result<SimilarityRefresh, string>> RefreshAsync(CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var refreshId = Guid.NewGuid().ToString("N");
            context.OperationName = $"{context.OperationName} ({refreshId})";
            var busySnapshots = 0;
            var attempt = 0;
            while (true)
            {
                attempt++;
                var snapshot = await MeasurePhaseAsync(
                    refreshId, attempt, "load snapshot",
                    () => LoadSnapshotAsync(context, token),
                    loaded => $"photos {loaded.Photos.Count}; hashed {loaded.HashedPhotoCount}; stale {loaded.StaleCount}",
                    token);
                var stale = snapshot.StaleCount;
                var hashedPhotos = snapshot.HashedPhotos;
                var affectedItems = await MeasurePhaseAsync(
                    refreshId, attempt, "expand affected pair components",
                    () => LoadAffectedPairItemsAsync(context, token),
                    affected => $"items {affected.Count}",
                    token, snapshot.Photos.Count, hashedPhotos.Count, stale, 0);
                foreach (var photo in hashedPhotos)
                {
                    if (affectedItems.Contains(photo.ItemId)) photo.PairsFound = false;
                }

                var components = new PairComponents(hashedPhotos.Count);
                if (affectedItems.Count > 0)
                {
                    var existing = await MeasurePhaseAsync(
                        refreshId, attempt, "seed existing pair components",
                        () => LoadExistingPairComponentsAsync(context, hashedPhotos, affectedItems, snapshot.Settings, token),
                        seeded => $"pairs {seeded.PairsRead}",
                        token, snapshot.Photos.Count, hashedPhotos.Count, stale, 0);
                    components = existing.Components;
                }

                var search = MeasurePhase(
                    refreshId, attempt, "find pairs", snapshot.Photos.Count, hashedPhotos.Count, stale, 0,
                    () => affectedItems.Count == 0 ? new PairSearchResult([], 0) : FindPairs(hashedPhotos, snapshot.Settings, components),
                    found => $"photos {snapshot.Photos.Count}; hashed {hashedPhotos.Count}; stale {stale}; affected {affectedItems.Count}; matches {found.Matches}; stored pairs {found.Pairs.Count}");

                try
                {
                    await using var sqliteTransaction = await MeasurePhaseAsync(
                        refreshId, attempt, "begin deferred transaction", () => database.BeginDeferredTransactionAsync(context, token),
                        _ => "transaction opened", token, snapshot.Photos.Count, hashedPhotos.Count, stale, search.Pairs.Count);
                    await using var transaction = await MeasurePhaseAsync(
                        refreshId, attempt, "attach transaction", () => context.Database.UseTransactionAsync(sqliteTransaction, token),
                        attached => attached is null ? "transaction not attached" : "transaction attached", token,
                        snapshot.Photos.Count, hashedPhotos.Count, stale, search.Pairs.Count)
                        ?? throw new InvalidOperationException("The deferred photo index transaction could not be attached to its context.");
                    var matches = await MeasurePhaseAsync(
                        refreshId, attempt, "revalidate snapshot",
                        async () => snapshot.Matches(await LoadSnapshotAsync(context, token)),
                        matchesSnapshot => matchesSnapshot ? "snapshot unchanged" : "snapshot changed", token,
                        snapshot.Photos.Count, hashedPhotos.Count, stale, search.Pairs.Count);
                    if (!matches)
                    {
                        await MeasurePhaseAsync(refreshId, attempt, "rollback stale snapshot", async () =>
                        {
                            await transaction.RollbackAsync(token);
                            return true;
                        }, _ => "transaction rolled back", token, snapshot.Photos.Count, hashedPhotos.Count, stale, search.Pairs.Count);
                        PhotoIndexLog.SimilarRefreshSnapshotChanged(logger, refreshId, attempt);
                        continue;
                    }

                    if (affectedItems.Count > 0)
                    {
                        _ = await MeasurePhaseAsync(
                            refreshId, attempt, "mark affected pairs stale",
                            () => context.Database.ExecuteSqlRawAsync(MarkAffectedPairsStaleSql, token),
                            updated => $"photos {updated}", token,
                            snapshot.Photos.Count, hashedPhotos.Count, stale, search.Pairs.Count);
                    }

                    _ = await MeasurePhaseAsync(
                        refreshId, attempt, "delete stale pairs",
                        () => context.Database.ExecuteSqlRawAsync(DeleteStalePairsSql, token),
                        deleted => $"rows {deleted}; stale photos {stale}; affected items {affectedItems.Count}", token,
                        snapshot.Photos.Count, hashedPhotos.Count, stale, search.Pairs.Count);
                    if (affectedItems.Count > 0)
                    {
                        await MeasurePhaseAsync(refreshId, attempt, "insert refreshed pairs", async () =>
                        {
                            context.SimilarPairs.AddRange(search.Pairs);
                            return await context.SaveChangesAsync(token);
                        }, saved => $"matches {search.Matches}; stored pairs {search.Pairs.Count}; saved entries {saved}", token,
                            snapshot.Photos.Count, hashedPhotos.Count, stale, search.Pairs.Count);
                        await MeasurePhaseAsync(
                            refreshId, attempt, "mark pairs found",
                            () => context.Photos.Where(photo => !photo.PairsFound)
                                .ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.PairsFound, true), token),
                            updated => $"photos {updated}", token,
                            snapshot.Photos.Count, hashedPhotos.Count, stale, search.Pairs.Count);
                    }

                    await MeasurePhaseAsync(refreshId, attempt, "commit", async () =>
                    {
                        await transaction.CommitAsync(token);
                        return true;
                    }, _ => "transaction committed", token, snapshot.Photos.Count, hashedPhotos.Count, stale, search.Pairs.Count);

                    return new SimilarityRefresh(stale, search.Matches);
                }
                catch (SqliteException exception) when (PhotoDatabase.IsBusySnapshot(exception) && busySnapshots++ < 3)
                {
                    PhotoIndexLog.SimilarRefreshBusySnapshot(logger, refreshId, attempt, exception.SqliteErrorCode, exception.SqliteExtendedErrorCode);
                    context.ChangeTracker.Clear();
                    await Task.Delay(TimeSpan.FromMilliseconds(50), token);
                }
            }
        }, cancellationToken);

    private async Task<T> MeasurePhaseAsync<T>(
        string refreshId,
        int attempt,
        string phase,
        Func<Task<T>> action,
        Func<T, string> details,
        CancellationToken cancellationToken,
        int? photos = null,
        int? hashed = null,
        int? stale = null,
        int? pairs = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PhotoIndexLog.SimilarRefreshPhaseStarted(logger, refreshId, attempt, phase, photos, hashed, stale, pairs);
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await action();
            PhotoIndexLog.SimilarRefreshPhaseCompleted(logger, refreshId, attempt, phase, Stopwatch.GetElapsedTime(started).TotalMilliseconds, details(result));
            return result;
        }
        catch (Exception exception)
        {
            LogPhaseFailure(refreshId, attempt, phase, started, exception);
            throw;
        }
    }

    private T MeasurePhase<T>(
        string refreshId,
        int attempt,
        string phase,
        int photos,
        int hashed,
        int stale,
        int pairs,
        Func<T> action,
        Func<T, string> details)
    {
        PhotoIndexLog.SimilarRefreshPhaseStarted(logger, refreshId, attempt, phase, photos, hashed, stale, pairs);
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = action();
            PhotoIndexLog.SimilarRefreshPhaseCompleted(logger, refreshId, attempt, phase, Stopwatch.GetElapsedTime(started).TotalMilliseconds, details(result));
            return result;
        }
        catch (Exception exception)
        {
            LogPhaseFailure(refreshId, attempt, phase, started, exception);
            throw;
        }
    }

    private void LogPhaseFailure(string refreshId, int attempt, string phase, long started, Exception exception)
    {
        var rootException = exception.GetBaseException();
        var (exceptionType, reason) = rootException is SqliteException sqliteException
            ? (nameof(SqliteException), $"SQLite error {sqliteException.SqliteErrorCode}; extended {sqliteException.SqliteExtendedErrorCode}")
            : (rootException.GetType().Name, rootException is OperationCanceledException ? "cancelled" : "operation failed");
        PhotoIndexLog.SimilarRefreshPhaseFailed(logger, refreshId, attempt, phase, Stopwatch.GetElapsedTime(started).TotalMilliseconds, exceptionType, reason);
    }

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

    private static async Task<RefreshSnapshot> LoadSnapshotAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        var photos = await context.Photos.AsNoTracking().OrderBy(photo => photo.ItemId)
            .Select(photo => new RefreshPhoto(
                photo.ItemId, photo.LocalPath != null, photo.PerceptualHashState, photo.PHash, photo.PairsFound, photo.CameraMake, photo.CameraModel, photo.DateTaken,
                photo.DateTakenEstimated))
            .ToListAsync(cancellationToken);

        return new RefreshSnapshot(photos, await LoadSettingsAsync(context, cancellationToken));
    }

    private static async Task<HashSet<Guid>> LoadAffectedPairItemsAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
        => await context.Database.SqlQueryRaw<Guid>(LoadAffectedPairItemsSql).ToHashSetAsync(cancellationToken);

    private static async Task<ExistingPairComponents> LoadExistingPairComponentsAsync(
        PhotoIndexDbContext context,
        IReadOnlyList<Photo> photos,
        IReadOnlySet<Guid> affectedItems,
        SimilaritySettings settings,
        CancellationToken cancellationToken)
    {
        var components = new PairComponents(photos.Count);
        var indexes = photos.Select((photo, index) => (photo.ItemId, index)).ToDictionary(pair => pair.ItemId, pair => pair.index);
        var pairsRead = 0L;
        var pairs = from pair in context.SimilarPairs.AsNoTracking()
                    join first in context.Photos.AsNoTracking() on pair.FirstItemId equals first.ItemId
                    join second in context.Photos.AsNoTracking() on pair.SecondItemId equals second.ItemId
                    where first.PairsFound && second.PairsFound
                    select new { pair.FirstItemId, pair.SecondItemId, pair.Distance };

        await foreach (var pair in pairs.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            pairsRead++;
            if (affectedItems.Contains(pair.FirstItemId) || affectedItems.Contains(pair.SecondItemId)
                || !indexes.TryGetValue(pair.FirstItemId, out var firstIndex) || !indexes.TryGetValue(pair.SecondItemId, out var secondIndex)) continue;

            var first = photos[firstIndex];
            var second = photos[secondIndex];
            if (settings.IsBurst(first, second, pair.Distance)) components.Bursts.Join(firstIndex, secondIndex);
            else if (pair.Distance <= settings.Threshold) components.Similar.Join(firstIndex, secondIndex);
        }

        return new ExistingPairComponents(components, pairsRead);
    }

    // Counts every match but stores only edges that join previously separate sets.
    private static PairSearchResult FindPairs(List<Photo> photos, SimilaritySettings settings, PairComponents components)
    {
        // Bound temporary neighbor lists so dense hash clusters do not materialize the full candidate graph.
        const int searchBatchSize = 4;
        var pairs = new List<SimilarPair>();
        var matches = 0L;
        void Add(int number, int other, int distance)
        {
            if (!photos[other].PairsFound && other > number) return;

            matches++;
            var joined = settings.IsBurst(photos[number], photos[other], distance)
                ? components.Bursts.Join(number, other)
                : components.Similar.Join(number, other);
            if (!joined) return;

            var (first, second) = (photos[number].ItemId, photos[other].ItemId);
            pairs.Add(first.CompareTo(second) < 0 ? new SimilarPair { FirstItemId = first, SecondItemId = second, Distance = distance } : new SimilarPair { FirstItemId = second, SecondItemId = first, Distance = distance });
        }

        var index = new HammingIndex([.. photos.Select(photo => photo.PHash!.Value)]);
        for (var start = 0; start < photos.Count; start += searchBatchSize)
        {
            var count = Math.Min(searchBatchSize, photos.Count - start);
            var similar = new IEnumerable<(int Index, int Distance)>[count];
            _ = Parallel.For(0, count, offset =>
            {
                var number = start + offset;
                similar[offset] = photos[number].PairsFound ? [] : index.Near(number, settings.Threshold);
            });
            for (var offset = 0; offset < count; offset++)
            {
                var number = start + offset;
                foreach (var (other, distance) in similar[offset]) Add(number, other, distance);
            }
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

        return new PairSearchResult(pairs, matches);
    }

    private sealed record ExistingPairComponents(PairComponents Components, long PairsRead);

    private sealed class PairComponents(int count)
    {
        public DisjointSets Similar { get; } = new(count);

        public DisjointSets Bursts { get; } = new(count);
    }

    private sealed class DisjointSets(int count)
    {
        private readonly int[] parents = Enumerable.Range(0, count).ToArray();
        private readonly byte[] ranks = new byte[count];

        public bool Join(int first, int second)
        {
            var firstRoot = Root(first);
            var secondRoot = Root(second);
            if (firstRoot == secondRoot) return false;

            if (ranks[firstRoot] < ranks[secondRoot]) parents[firstRoot] = secondRoot;
            else if (ranks[firstRoot] > ranks[secondRoot]) parents[secondRoot] = firstRoot;
            else
            {
                parents[secondRoot] = firstRoot;
                ranks[firstRoot]++;
            }

            return true;
        }

        private int Root(int node)
        {
            while (parents[node] != node) node = parents[node] = parents[parents[node]];

            return node;
        }
    }

    private sealed record PairSearchResult(List<SimilarPair> Pairs, long Matches);

    private sealed record RefreshPhoto(
        Guid ItemId,
        bool IsOnDisk,
        ProcessingState PerceptualHashState,
        long? PHash,
        bool PairsFound,
        string? CameraMake,
        string? CameraModel,
        DateTime? DateTaken,
        bool? DateTakenEstimated);

    private sealed record RefreshSnapshot(IReadOnlyList<RefreshPhoto> Photos, SimilaritySettings Settings)
    {
        public int StaleCount => Photos.Count(photo => !photo.PairsFound);

        public int HashedPhotoCount => Photos.Count(photo => photo.IsOnDisk && photo.PerceptualHashState == ProcessingState.Done && photo.PHash is not null);

        public List<Photo> HashedPhotos => [.. Photos
            .Where(photo => photo.IsOnDisk && photo.PerceptualHashState == ProcessingState.Done && photo.PHash is not null)
            .Select(photo => new Photo
            {
                ItemId = photo.ItemId, PHash = photo.PHash, PairsFound = photo.PairsFound, CameraMake = photo.CameraMake, CameraModel = photo.CameraModel,
                DateTaken = photo.DateTaken, DateTakenEstimated = photo.DateTakenEstimated
            })];

        public bool Matches(RefreshSnapshot other) => Settings == other.Settings && Photos.SequenceEqual(other.Photos);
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
