using System.Security.Cryptography;
using System.Text;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Duplicates;

/// <summary>Which sets of duplicates to review.</summary>
internal enum DuplicateKind
{
    /// <summary>Byte-for-byte copies of any kind of file, from <see cref="ExactDuplicates"/>.</summary>
    Exact,

    /// <summary>Photos that look alike, from <see cref="SimilarPhotos"/>.</summary>
    Similar,

    /// <summary>Shots of a burst, from <see cref="SimilarPhotos"/>.</summary>
    Burst
}

/// <summary>Which sets to review.</summary>
/// <param name="AccountId">Only sets with a photo in this account; <see langword="null"/> for every account.</param>
/// <param name="Folder">Only sets with a photo whose folder path contains this text, ignoring case; empty for every folder.</param>
/// <param name="IncludeNotDuplicates">Whether to list sets the user marked not duplicates; they never count in the totals.</param>
internal sealed record ReviewFilter(Guid? AccountId = null, string? Folder = null, bool IncludeNotDuplicates = false)
{
    /// <summary>Whether a set with these photos passes the account and folder filters.</summary>
    public bool Matches(IReadOnlyList<Photo> photos)
        => (AccountId is null || photos.Any(photo => photo.AccountId == AccountId))
           && (string.IsNullOrWhiteSpace(Folder) || photos.Any(photo => Path.GetDirectoryName(photo.LocalPath)?.Contains(Folder.Trim(), StringComparison.OrdinalIgnoreCase) == true));
}

/// <summary>One set of duplicates with the photo to keep. Every photo but <see cref="Keeper"/> could go, unless <see cref="NotDuplicates"/>.</summary>
/// <param name="Kind">Exact copies, similar photos or a burst.</param>
/// <param name="DecisionKey">Names the set by its content, so the user's decisions about it outlive paging and refreshes.</param>
/// <param name="WastedBytes">The space the set wastes, as its source counts it.</param>
/// <param name="Photos">The set's photos, in its source's order.</param>
/// <param name="Suggested">The keeper <see cref="KeeperRules"/> suggests and why.</param>
/// <param name="Keeper">The photo to keep: the user's choice, else the suggested one.</param>
/// <param name="Reason">Why <paramref name="Keeper"/> is kept; <see cref="KeeperReason.ChosenByUser"/> for the user's choice.</param>
/// <param name="NotDuplicates">Whether the user marked the set not duplicates.</param>
/// <param name="PageKey">The source's page key: pass the set as <c>after</c> for the next page.</param>
internal sealed record ReviewSet(
    DuplicateKind Kind,
    string DecisionKey,
    long WastedBytes,
    IReadOnlyList<Photo> Photos,
    KeeperSuggestion Suggested,
    Photo Keeper,
    KeeperReason Reason,
    bool NotDuplicates,
    object PageKey);

/// <summary>The totals over every set that passes a filter, leaving out sets marked not duplicates.</summary>
/// <param name="Sets">How many sets.</param>
/// <param name="RedundantPhotos">How many photos could go, keeping one per set.</param>
/// <param name="WastedBytes">The space the sets waste.</param>
/// <param name="NotHashed">How many photos are not hashed yet, so are in no set.</param>
/// <param name="OnlineOnly">For exact copies, how many files are stored only online, so are in no set; 0 for the other kinds.</param>
internal sealed record ReviewTotals(int Sets, long RedundantPhotos, long WastedBytes, long NotHashed, long OnlineOnly = 0);

/// <summary>
/// Sets of exact duplicates, similar photos or bursts, each with a suggested keeper (<see cref="KeeperRules"/>) and the user's decisions, which are kept in the
/// <c>DuplicateDecisions</c> table of the photo index. Pages come from <see cref="ExactDuplicates"/> and <see cref="SimilarPhotos"/> in their order, most wasted space first.
/// A burst's shots use the <see cref="Photo.Sharpness"/> the photo quality worker stored; a shot not scored yet is measured when its page is read.
/// Needs no UI, so an export can read every set's keeper and reason through <see cref="PageAsync"/>.
/// </summary>
/// <param name="database">The photo index, where the decisions are kept.</param>
/// <param name="exact">Finds exact duplicates.</param>
/// <param name="similar">Finds similar photos and bursts.</param>
internal sealed class DuplicateReview(PhotoDatabase database, ExactDuplicates exact, SimilarPhotos similar)
{
    private const int BatchSize = 200;

    /// <summary>
    /// Names a set by its content: <c>exact:&lt;size&gt;:&lt;hash&gt;</c>, which another copy joining the set leaves alone; for similar photos and bursts,
    /// the kind and a SHA-256 of the sorted contents of its members (size and hash, else the path), so a set that gains or loses a photo is reviewed afresh.
    /// </summary>
    public static string DecisionKey(DuplicateKind kind, IReadOnlyList<Photo> photos)
    {
        if (kind == DuplicateKind.Exact) return $"exact:{photos[0].Size}:{photos[0].LocalHash}";

        var contents = string.Join('\n', photos.Select(photo => photo.LocalHash is null ? photo.LocalPath : $"{photo.Size}:{photo.LocalHash}").Order(StringComparer.Ordinal));

        return $"{(kind == DuplicateKind.Burst ? "burst" : "similar")}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contents)))}";
    }

    /// <summary>One page of the sets that pass <paramref name="filter"/>, in their source's order, with their keepers.</summary>
    /// <param name="kind">Exact copies, similar photos or bursts.</param>
    /// <param name="filter">Which sets to list.</param>
    /// <param name="after">The last set of the previous page; <see langword="null"/> for the first page.</param>
    /// <param name="take">The most sets to return.</param>
    /// <returns>The sets, fewer than <paramref name="take"/> on the last page; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<ReviewSet>, string>> PageAsync(DuplicateKind kind, ReviewFilter filter, ReviewSet? after, int take, CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<ReviewSet>>(async (context, token) =>
        {
            var decisions = await context.DuplicateDecisions.AsNoTracking().ToDictionaryAsync(decision => decision.SetKey, token);
            var page = new List<ReviewSet>();
            var cursor = after?.PageKey;
            // A caller that wants everything gets it in one read: similar photos work out every set again for each batch.
            var batchSize = Math.Max(BatchSize, take);
            while (page.Count < take)
            {
                var batch = await BatchAsync(kind, cursor, batchSize, token);
                foreach (var (pageKey, wasted, photos) in batch.TakeWhile(_ => page.Count < take))
                {
                    var key = DecisionKey(kind, photos);
                    var decision = decisions.GetValueOrDefault(key);
                    if ((decision?.NotDuplicates == true && !filter.IncludeNotDuplicates) || !filter.Matches(photos)) continue;

                    var sharpness = kind == DuplicateKind.Burst ? await Task.Run(() => MeasureSharpness(photos), token) : null;
                    var suggested = KeeperRules.Suggest(photos, sharpness);
                    page.Add(WithDecision(new ReviewSet(kind, key, wasted, photos, suggested, suggested.Keeper, suggested.Reason, false, pageKey), decision));
                }

                if (batch.Count < batchSize) break;

                cursor = batch[^1].PageKey;
            }

            return page;
        }, cancellationToken);

    /// <summary>The totals over every set that passes the account and folder filters, leaving out sets marked not duplicates.</summary>
    /// <param name="kind">Exact copies, similar photos or bursts.</param>
    /// <param name="filter">Which sets to count.</param>
    /// <returns>The totals; or why the photo index could not be read.</returns>
    public Task<Result<ReviewTotals, string>> TotalsAsync(DuplicateKind kind, ReviewFilter filter, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var dismissed = (await context.DuplicateDecisions.Where(decision => decision.NotDuplicates).Select(decision => decision.SetKey).ToListAsync(token)).ToHashSet(StringComparer.Ordinal);
            var sets = (await BatchAsync(kind, null, int.MaxValue, token)).Where(set => filter.Matches(set.Photos) && !dismissed.Contains(DecisionKey(kind, set.Photos))).ToList();
            var totals = new ReviewTotals(sets.Count, sets.Sum(set => (long)set.Photos.Count - 1), sets.Sum(set => set.WastedBytes), 0);
            if (kind != DuplicateKind.Exact) return totals with { NotHashed = Value(await similar.TotalsAsync(SimilarKind.Similar, token)).NotHashed };

            var every = Value(await exact.TotalsAsync(token));

            return totals with { NotHashed = every.NotHashed, OnlineOnly = every.OnlineOnly };
        }, cancellationToken);

    /// <summary>
    /// The photos the sets of similar photos and the bursts keep, leaving out sets marked not duplicates; none of them may be removed as an exact copy.
    /// A burst with a shot not scored yet, and no keeper chosen by the user, keeps every shot: scoring them here would decode each one.
    /// </summary>
    /// <returns>The kept photos' absolute paths; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlySet<string>, string>> KeptPathsAsync(CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlySet<string>>(async (context, token) =>
        {
            var decisions = await context.DuplicateDecisions.AsNoTracking().ToDictionaryAsync(decision => decision.SetKey, token);
            var kept = new HashSet<string>(StringComparer.Ordinal);
            foreach (var kind in new[] { DuplicateKind.Similar, DuplicateKind.Burst })
            {
                foreach (var (_, _, photos) in await BatchAsync(kind, null, int.MaxValue, token))
                {
                    var decision = decisions.GetValueOrDefault(DecisionKey(kind, photos));
                    if (decision?.NotDuplicates == true) continue;

                    var chosen = photos.FirstOrDefault(photo => photo.LocalPath is not null && photo.LocalPath == decision?.KeeperPath);
                    IEnumerable<Photo> keepers = chosen is not null ? [chosen]
                        : kind == DuplicateKind.Similar ? [KeeperRules.Suggest(photos).Keeper]
                        : photos.Any(photo => photo.LocalPath is not null && photo.Sharpness is null) ? photos
                        : [KeeperRules.Suggest(photos, photos.Where(photo => photo.Sharpness is not null).ToDictionary(photo => photo.ItemId, photo => photo.Sharpness!.Value)).Keeper];
                    kept.UnionWith(keepers.Select(photo => photo.LocalPath).OfType<string>());
                }
            }

            return kept;
        }, cancellationToken);

    /// <summary>Keeps <paramref name="keeper"/> in place of the suggested photo; choosing the suggested photo again forgets the choice.</summary>
    /// <param name="set">The set.</param>
    /// <param name="keeper">One of the set's photos.</param>
    /// <returns>The set with its new keeper; or why the choice could not be saved.</returns>
    public Task<Result<ReviewSet, string>> SetKeeperAsync(ReviewSet set, Photo keeper, CancellationToken cancellationToken)
        => SaveAsync(set, decision => decision.KeeperPath = keeper.ItemId == set.Suggested.Keeper.ItemId ? null : keeper.LocalPath, cancellationToken);

    /// <summary>Marks the set not duplicates, or duplicates again.</summary>
    /// <param name="set">The set.</param>
    /// <param name="notDuplicates">Whether its photos are not duplicates.</param>
    /// <returns>The set as marked; or why the mark could not be saved.</returns>
    public Task<Result<ReviewSet, string>> MarkNotDuplicatesAsync(ReviewSet set, bool notDuplicates, CancellationToken cancellationToken)
        => SaveAsync(set, decision => decision.NotDuplicates = notDuplicates, cancellationToken);

    /// <summary>The accounts that hold files in the photo index, by name.</summary>
    /// <returns>The accounts; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<AccountOption>, string>> AccountsAsync(CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<AccountOption>>(async (context, token) =>
            (await context.Photos.IgnoreQueryFilters().Select(photo => new { photo.AccountId, photo.AccountName }).Distinct().ToListAsync(token))
            .Select(account => new AccountOption(account.AccountId, account.AccountName)).OrderBy(account => account.Name, StringComparer.CurrentCultureIgnoreCase).ToList(), cancellationToken);

    private static ReviewSet WithDecision(ReviewSet set, DuplicateDecision? decision)
    {
        var chosen = decision?.KeeperPath is { } path ? set.Photos.FirstOrDefault(photo => photo.LocalPath == path) : null;

        return set with
        {
            Keeper = chosen ?? set.Suggested.Keeper, Reason = chosen is null ? set.Suggested.Reason : KeeperReason.ChosenByUser, NotDuplicates = decision?.NotDuplicates == true
        };
    }

    private static Dictionary<Guid, double> MeasureSharpness(IReadOnlyList<Photo> photos)
        => photos.Where(photo => photo.LocalPath is not null)
            .Select(photo => (photo.ItemId, Sharpness: photo.Sharpness is { } stored ? Option.Some(stored) : Sharpness.Measure(photo.LocalPath!)))
            .Where(measured => measured.Sharpness is Option<double>.Some)
            .ToDictionary(measured => measured.ItemId, measured => ((Option<double>.Some)measured.Sharpness).Value);

    // The sources return Results; a failure ends the read, and ReadAsync turns the exception back into its message.
    private static T Value<T>(Result<T, string> result) => result.Match(value => value, reason => throw new InvalidOperationException(reason));

    private async Task<List<(object PageKey, long WastedBytes, IReadOnlyList<Photo> Photos)>> BatchAsync(DuplicateKind kind, object? after, int take, CancellationToken cancellationToken)
        => kind == DuplicateKind.Exact
            ? [.. Value(await exact.PageAsync((ExactDuplicateSetKey?)after, take, cancellationToken)).Select(set => ((object)set.Key, set.Key.WastedBytes, set.Photos))]
            : [.. Value(await similar.PageAsync(kind == DuplicateKind.Burst ? SimilarKind.Burst : SimilarKind.Similar, (SimilarSetKey?)after, take, cancellationToken))
                .Select(set => ((object)set.Key, set.Key.WastedBytes, set.Photos))];

    private Task<Result<ReviewSet, string>> SaveAsync(ReviewSet set, Action<DuplicateDecision> change, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var decision = await context.DuplicateDecisions.SingleOrDefaultAsync(row => row.SetKey == set.DecisionKey, token)
                           ?? context.DuplicateDecisions.Add(new DuplicateDecision { SetKey = set.DecisionKey }).Entity;
            change(decision);
            _ = await context.SaveChangesAsync(token);

            return WithDecision(set, decision);
        }, cancellationToken);
}
