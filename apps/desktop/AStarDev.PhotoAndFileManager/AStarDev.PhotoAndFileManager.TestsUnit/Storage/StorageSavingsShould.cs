using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Cleanup;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Storage;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Storage;

public sealed class StorageSavingsShould : IDisposable
{
    private static readonly Guid Ada = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task total_one_account_s_duplicates_and_clutter_by_reason()
    {
        _ = await SeedAsync("/home/ada/Downloads/a.jpg", 100, "a");
        _ = await SeedAsync("/home/ada/Pictures/a.jpg", 100, "a");
        _ = await SeedAsync("/home/ada/Pictures/shot.png", 50, "shot", screenshot: true);

        var ada = (await CalculateAsync()).ShouldHaveSingleItem();

        (ada.AccountId, ada.AccountName).ShouldBe((Ada, "Ada"));
        ada.ByReason.ShouldBe(new Dictionary<SavingReason, SavingAmount> { [SavingReason.ExactDuplicates] = new(1, 100), [SavingReason.Screenshots] = new(1, 50) });
        (ada.Total, ada.AlsoInAnotherAccount).ShouldBe((new SavingAmount(2, 150), SavingAmount.None));
    }

    [Fact]
    public async Task count_a_copy_whose_keeper_is_in_another_account_apart()
    {
        _ = await SeedAsync("/home/ada/Pictures/b.jpg", 300, "b");
        _ = await SeedAsync("/home/bob/Downloads/b.jpg", 300, "b", Bob, "Bob");

        var savings = await CalculateAsync();

        savings.Select(account => (account.AccountName, account.Total, account.AlsoInAnotherAccount)).ShouldBe([("Bob", SavingAmount.None, new SavingAmount(1, 300))]);
    }

    [Fact]
    public async Task move_the_space_between_accounts_when_the_keeper_moves()
    {
        _ = await SeedAsync("/home/ada/Pictures/c.jpg", 200, "c");
        _ = await SeedAsync("/home/ada/Downloads/c.jpg", 200, "c");
        var bobs = await SeedAsync("/home/bob/Downloads/c.jpg", 200, "c", Bob, "Bob");
        var before = Summary(await CalculateAsync());
        var set = (await Review().PageAsync(DuplicateKind.Exact, new ReviewFilter(), null, 10, Token)).ShouldBeOfType<Ok<IReadOnlyList<ReviewSet>, string>>().Value.Single();

        _ = await Review().SetKeeperAsync(set, set.Photos.Single(photo => photo.ItemId == bobs.ItemId), Token);

        before.ShouldBe(["Ada: 1 x 200, elsewhere 0 x 0", "Bob: 0 x 0, elsewhere 1 x 200"]);
        Summary(await CalculateAsync()).ShouldBe(["Ada: 0 x 0, elsewhere 2 x 400"]);
    }

    [Fact]
    public async Task count_a_file_once_under_duplicates_before_clean_up()
    {
        _ = await SeedAsync("/home/ada/Downloads/d.png", 80, "d", screenshot: true);
        _ = await SeedAsync("/home/ada/Pictures/d.png", 80, "d", screenshot: true);

        var ada = (await CalculateAsync()).ShouldHaveSingleItem();

        ada.ByReason.ShouldBe(new Dictionary<SavingReason, SavingAmount> { [SavingReason.ExactDuplicates] = new(1, 80), [SavingReason.Screenshots] = new(1, 80) });
    }

    public void Dispose() => temporary.Dispose();

    private static IReadOnlyList<string> Summary(IReadOnlyList<AccountSavings> savings)
        => [.. savings.Select(account => $"{account.AccountName}: {account.Total.Files} x {account.Total.Bytes}, elsewhere {account.AlsoInAnotherAccount.Files} x {account.AlsoInAnotherAccount.Bytes}")];

    private DuplicateReview Review() => new(temporary.Database, new ExactDuplicates(temporary.Database), new SimilarPhotos(temporary.Database));

    private async Task<IReadOnlyList<AccountSavings>> CalculateAsync()
        => (await new StorageSavings(Review(), new CleanupReview(temporary.Database)).CalculateAsync(CleanupThresholds.Default, Token))
            .ShouldBeOfType<Ok<IReadOnlyList<AccountSavings>, string>>().Value;

    private async Task<Photo> SeedAsync(string localPath, long size, string hash, Guid? account = null, string accountName = "Ada", bool screenshot = false)
    {
        var database = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = account ?? Ada, AccountName = accountName, RelativePath = Path.GetFileName(localPath), LocalPath = localPath, Size = size,
            LocalHash = hash, ScreenshotRule = screenshot ? ScreenshotRule.Name : null
        };
        await using var context = database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }
}
