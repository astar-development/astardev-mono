using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Cleanup;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.Storage;

/// <summary>Why space could be saved; a file counts under the first that applies, in this order.</summary>
internal enum SavingReason
{
    /// <summary>A byte-for-byte copy of the keeper.</summary>
    ExactDuplicates,

    /// <summary>A photo that looks like the keeper.</summary>
    SimilarShots,

    /// <summary>A shot of a burst other than the keeper.</summary>
    Bursts,

    /// <summary>A screenshot.</summary>
    Screenshots,

    /// <summary>A blurry or badly exposed shot.</summary>
    Blurry,

    /// <summary>A large video.</summary>
    LargeVideos
}

/// <summary>How many files, and bytes, could go.</summary>
/// <param name="Files">How many files.</param>
/// <param name="Bytes">Their total size.</param>
internal sealed record SavingAmount(int Files, long Bytes)
{
    /// <summary>Nothing.</summary>
    public static SavingAmount None { get; } = new(0, 0);

    /// <summary>This plus one file of <paramref name="bytes"/>.</summary>
    public SavingAmount Plus(long bytes) => new(Files + 1, Bytes + bytes);
}

/// <summary>The space one account could save.</summary>
/// <param name="AccountId">The account.</param>
/// <param name="AccountName">Its name.</param>
/// <param name="ByReason">What could go, by why; a reason with nothing is left out.</param>
/// <param name="AlsoInAnotherAccount">Duplicates kept in another account: removing them frees this account but leaves the photo in only that other one.</param>
internal sealed record AccountSavings(Guid AccountId, string AccountName, IReadOnlyDictionary<SavingReason, SavingAmount> ByReason, SavingAmount AlsoInAnotherAccount)
{
    /// <summary>The total over every reason, not counting <see cref="AlsoInAnotherAccount"/>.</summary>
    public SavingAmount Total => new(ByReason.Values.Sum(amount => amount.Files), ByReason.Values.Sum(amount => amount.Bytes));
}

/// <summary>
/// Works out, per account, how much space removing duplicates and clutter would free, from the duplicate sets with their keepers and the clean-up candidates
/// already found. Every photo in a set but its keeper could go; one whose keeper is in another account counts apart. A file counts once, under the first
/// reason that applies: duplicates first, then clean-up. Nothing is deleted.
/// </summary>
/// <param name="duplicates">The duplicate sets and their keepers.</param>
/// <param name="cleanup">The clean-up candidates.</param>
internal sealed class StorageSavings(DuplicateReview duplicates, CleanupReview cleanup)
{
    private static readonly (DuplicateKind Kind, SavingReason Reason)[] DuplicateReasons =
        [(DuplicateKind.Exact, SavingReason.ExactDuplicates), (DuplicateKind.Similar, SavingReason.SimilarShots), (DuplicateKind.Burst, SavingReason.Bursts)];

    private static readonly (CleanupKind Kind, SavingReason Reason)[] CleanupReasons =
        [(CleanupKind.Screenshots, SavingReason.Screenshots), (CleanupKind.Blurry, SavingReason.Blurry), (CleanupKind.LargeVideos, SavingReason.LargeVideos)];

    /// <summary>The savings of every account with something to save, by account name.</summary>
    /// <param name="thresholds">What counts as clutter.</param>
    /// <returns>The savings; or why the photo index could not be read.</returns>
    public async Task<Result<IReadOnlyList<AccountSavings>, string>> CalculateAsync(CleanupThresholds thresholds, CancellationToken cancellationToken)
    {
        var counted = new HashSet<Guid>();
        var accounts = new Dictionary<Guid, (string Name, Dictionary<SavingReason, SavingAmount> ByReason, SavingAmount Elsewhere)>();

        void Add(Photo photo, SavingReason? reason)
        {
            var account = accounts.TryGetValue(photo.AccountId, out var known) ? known : (Name: photo.AccountName, ByReason: new Dictionary<SavingReason, SavingAmount>(), Elsewhere: SavingAmount.None);
            if (reason is { } why) account.ByReason[why] = account.ByReason.GetValueOrDefault(why, SavingAmount.None).Plus(photo.Size);
            else account.Elsewhere = account.Elsewhere.Plus(photo.Size);

            accounts[photo.AccountId] = account;
        }

        foreach (var (kind, reason) in DuplicateReasons)
        {
            var read = await duplicates.PageAsync(kind, new ReviewFilter(), null, int.MaxValue, cancellationToken);
            if (read is Fail<IReadOnlyList<ReviewSet>, string> failed) return failed.Error;

            foreach (var set in ((Ok<IReadOnlyList<ReviewSet>, string>)read).Value)
            {
                foreach (var photo in set.Photos.Where(photo => photo.ItemId != set.Keeper.ItemId && counted.Add(photo.ItemId)))
                {
                    Add(photo, photo.AccountId == set.Keeper.AccountId ? reason : null);
                }
            }
        }

        foreach (var (kind, reason) in CleanupReasons)
        {
            switch (await cleanup.PageAsync(kind, thresholds, 0, int.MaxValue, cancellationToken))
            {
                case Fail<IReadOnlyList<CleanupItem>, string> failed:
                    return failed.Error;
                case Ok<IReadOnlyList<CleanupItem>, string> items:
                    foreach (var item in items.Value.Where(item => counted.Add(item.Photo.ItemId))) Add(item.Photo, reason);
                    break;
            }
        }

        List<AccountSavings> savings = [.. accounts.Select(account => new AccountSavings(account.Key, account.Value.Name, account.Value.ByReason, account.Value.Elsewhere))
            .OrderBy(account => account.AccountName, StringComparer.CurrentCultureIgnoreCase)];

        return Result.Success<IReadOnlyList<AccountSavings>, string>(savings);
    }
}
