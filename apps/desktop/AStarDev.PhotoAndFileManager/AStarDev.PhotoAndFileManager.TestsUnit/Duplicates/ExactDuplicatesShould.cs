using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Duplicates;

public sealed class ExactDuplicatesShould : IDisposable
{
    private static readonly Guid Ada = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task group_copies_of_the_same_size_and_hash_within_one_account()
    {
        var first = await SeedAsync("/home/ada/OneDrive/a.jpg", 100, "hash-1");
        var second = await SeedAsync("/home/ada/OneDrive/b.jpg", 100, "hash-1");
        _ = await SeedAsync("/home/ada/OneDrive/other-size.jpg", 200, "hash-1");
        _ = await SeedAsync("/home/ada/OneDrive/other-hash.jpg", 100, "hash-2");

        var sets = await PageAsync(null, 10);

        var set = sets.ShouldHaveSingleItem();
        set.Key.ShouldBe(new ExactDuplicateSetKey(100, 100, "hash-1"));
        set.Photos.Select(photo => photo.ItemId).ShouldBe([first.ItemId, second.ItemId]);
        set.Copies.ShouldBe(2);
        set.SpansAccounts.ShouldBeFalse();
    }

    [Fact]
    public async Task group_copies_across_accounts_and_mark_the_set()
    {
        var taken = new DateTime(2024, 5, 1, 10, 30, 0);
        _ = await SeedAsync("/home/ada/OneDrive/a.jpg", 100, "hash-1");
        _ = await SeedAsync("/home/bob/OneDrive/a.jpg", 100, "hash-1", Bob, "Bob", taken);

        var set = (await PageAsync(null, 10)).ShouldHaveSingleItem();

        set.SpansAccounts.ShouldBeTrue();
        set.Photos.Select(photo => (photo.AccountId, photo.AccountName, photo.RelativePath, photo.LocalPath, photo.Size, photo.DateTaken))
            .ShouldBe([(Ada, "Ada", "a.jpg", "/home/ada/OneDrive/a.jpg", 100L, (DateTime?)null), (Bob, "Bob", "a.jpg", "/home/bob/OneDrive/a.jpg", 100L, taken)]);
    }

    [Fact]
    public async Task count_one_file_reached_through_two_sync_jobs_once()
    {
        _ = await SeedAsync("/home/ada/OneDrive/Pictures/a.jpg", 100, "hash-1", relativePath: "Pictures/a.jpg");
        _ = await SeedAsync("/home/ada/OneDrive/Pictures/a.jpg", 100, "hash-1", relativePath: "a.jpg");

        (await PageAsync(null, 10)).ShouldBeEmpty();
        (await TotalsAsync()).ShouldBe(new ExactDuplicateTotals(0, 0, 0, 0, 0));

        _ = await SeedAsync("/home/ada/OneDrive/Backup/a.jpg", 100, "hash-1");

        var set = (await PageAsync(null, 10)).ShouldHaveSingleItem();
        set.Copies.ShouldBe(2);
        set.Photos.Select(photo => photo.LocalPath).ShouldBe(["/home/ada/OneDrive/Backup/a.jpg", "/home/ada/OneDrive/Pictures/a.jpg"]);
        set.Key.WastedBytes.ShouldBe(100);
    }

    [Fact]
    public async Task count_photos_not_hashed_yet_or_only_online_without_grouping_them()
    {
        _ = await SeedAsync("/home/ada/OneDrive/a.jpg", 100, null);
        _ = await SeedAsync("/home/ada/OneDrive/b.jpg", 100, null);
        _ = await SeedAsync("/home/ada/OneDrive/b.jpg", 100, null, relativePath: "b.jpg through a second job");
        _ = await SeedAsync(null, 100, null, relativePath: "cloud-only.jpg");

        (await PageAsync(null, 10)).ShouldBeEmpty();
        (await TotalsAsync()).ShouldBe(new ExactDuplicateTotals(0, 0, 0, 2, 1));
    }

    [Fact]
    public async Task order_sets_by_wasted_space_and_total_them_page_by_page()
    {
        await SeedCopiesAsync("small-many", 10, 5);
        await SeedCopiesAsync("large-pair", 100, 2);
        await SeedCopiesAsync("medium-three", 30, 3);
        await SeedCopiesAsync("tie-b", 50, 2);
        await SeedCopiesAsync("tie-a", 50, 2);
        _ = await SeedAsync("/home/ada/OneDrive/unique.jpg", 1000, "unique");
        _ = await SeedAsync("/home/ada/OneDrive/unhashed.jpg", 1000, null);

        var first = await PageAsync(null, 2);
        var second = await PageAsync(first[^1].Key, 2);
        var third = await PageAsync(second[^1].Key, 2);

        first.Concat(second).Concat(third).Select(set => (set.Key.LocalHash, set.Key.WastedBytes))
            .ShouldBe([("large-pair", 100L), ("medium-three", 60L), ("tie-a", 50L), ("tie-b", 50L), ("small-many", 40L)]);
        third.Count.ShouldBe(1);
        (await PageAsync(third[^1].Key, 2)).ShouldBeEmpty();
        (await TotalsAsync()).ShouldBe(new ExactDuplicateTotals(5, 4 + 1 + 2 + 1 + 1, 300, 1, 0));
    }

    [Fact]
    public async Task find_candidate_sets_through_the_size_and_hash_index()
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        await using var command = ExactDuplicates.Sets(context, null).CreateDbCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
        await context.Database.OpenConnectionAsync(Token);

        var plan = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(Token))
            while (await reader.ReadAsync(Token)) plan.Add(reader.GetString(3));

        plan.ShouldContain(detail => detail.Contains("COVERING INDEX IX_Photos_Size_LocalHash"));
        plan.ShouldNotContain(detail => detail.StartsWith("SCAN") && detail.Contains("Photos") && !detail.Contains("INDEX"));
    }

    public void Dispose() => temporary.Dispose();

    internal async Task<List<ExactDuplicateSet>> PageAsync(ExactDuplicateSetKey? after, int take)
        => (await new ExactDuplicates(temporary.Database).PageAsync(after, take, Token)).ShouldBeOfType<Ok<IReadOnlyList<ExactDuplicateSet>, string>>().Value.ToList();

    internal async Task<ExactDuplicateTotals> TotalsAsync()
        => (await new ExactDuplicates(temporary.Database).TotalsAsync(Token)).ShouldBeOfType<Ok<ExactDuplicateTotals, string>>().Value;

    private async Task SeedCopiesAsync(string hash, long size, int copies)
    {
        for (var copy = 0; copy < copies; copy++) _ = await SeedAsync($"/home/ada/OneDrive/{hash}/{copy}.jpg", size, hash);
    }

    private async Task<Photo> SeedAsync(string? localPath, long size, string? hash, Guid? account = null, string accountName = "Ada", DateTime? taken = null, string? relativePath = null)
    {
        var database = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(),
            AccountId = account ?? Ada,
            AccountName = accountName,
            RelativePath = relativePath ?? Path.GetFileName(localPath) ?? string.Empty,
            LocalPath = localPath,
            Size = size,
            LocalHash = hash,
            ModifiedUtc = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero),
            FirstSeenUtc = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero),
            DateTaken = taken
        };
        await using var context = database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }
}
