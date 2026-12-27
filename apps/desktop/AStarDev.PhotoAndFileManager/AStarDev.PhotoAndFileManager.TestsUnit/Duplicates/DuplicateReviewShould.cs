using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Duplicates;

public sealed class DuplicateReviewShould : IDisposable
{
    private static readonly Guid Ada = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly DateTime Noon = new(2024, 6, 1, 12, 0, 0);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly string folder = Directory.CreateTempSubdirectory("duplicate-review-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task suggest_a_keeper_with_its_reason_for_each_exact_set_most_wasted_space_first()
    {
        _ = await SeedAsync("/home/ada/Downloads/a.jpg", 100, "small");
        var small = await SeedAsync("/home/ada/Pictures/a.jpg", 100, "small");
        _ = await SeedAsync("/home/ada/Pictures/2024/b.jpg", 500, "large", taken: Noon.AddDays(1));
        var large = await SeedAsync("/home/ada/Old/very/deep/b.jpg", 500, "large", taken: Noon);

        var sets = await PageAsync(DuplicateKind.Exact, new ReviewFilter(), null, 10);

        sets.Select(set => (set.Kind, set.WastedBytes, set.Keeper.ItemId, set.Reason, set.NotDuplicates))
            .ShouldBe([(DuplicateKind.Exact, 500L, large.ItemId, KeeperReason.EarliestTaken, false), (DuplicateKind.Exact, 100L, small.ItemId, KeeperReason.NotInDownloadsFolder, false)]);
        sets[0].Suggested.ShouldBe(new KeeperSuggestion(sets[0].Keeper, KeeperReason.EarliestTaken));
    }

    [Fact]
    public async Task page_through_the_sets_that_match_the_account_and_folder_filters()
    {
        await SeedCopiesAsync("ada-only", 400, ("/home/ada/Pictures", Ada), ("/home/ada/Backup", Ada));
        await SeedCopiesAsync("both", 300, ("/home/ada/Pictures", Ada), ("/home/bob/Camera Roll", Bob));
        await SeedCopiesAsync("bob-only", 200, ("/home/bob/Camera Roll", Bob), ("/home/bob/Backup", Bob));
        await SeedCopiesAsync("bob-holiday", 100, ("/home/bob/Holiday", Bob), ("/home/bob/Backup", Bob));

        var bob = new ReviewFilter(Bob);
        var first = await PageAsync(DuplicateKind.Exact, bob, null, 2);
        var second = await PageAsync(DuplicateKind.Exact, bob, first[^1], 2);

        first.Concat(second).Select(set => set.WastedBytes).ShouldBe([300L, 200L, 100L]);
        (await PageAsync(DuplicateKind.Exact, new ReviewFilter(Folder: "camera roll"), null, 10)).Select(set => set.WastedBytes).ShouldBe([300L, 200L]);
        (await PageAsync(DuplicateKind.Exact, new ReviewFilter(Ada, "backup"), null, 10)).Select(set => set.WastedBytes).ShouldBe([400L]);
        (await TotalsAsync(DuplicateKind.Exact, bob)).ShouldBe(new ReviewTotals(3, 3, 600, 0));
    }

    [Fact]
    public async Task remember_the_keeper_the_user_picks_and_forget_it_when_they_pick_the_suggested_one_again()
    {
        var picked = await SeedAsync("/home/ada/Downloads/a.jpg", 100, "hash");
        var suggested = await SeedAsync("/home/ada/Pictures/a.jpg", 100, "hash");
        var set = (await PageAsync(DuplicateKind.Exact, new ReviewFilter(), null, 10)).ShouldHaveSingleItem();

        var changed = (await Review().SetKeeperAsync(set, picked, Token)).ShouldBeOfType<Ok<ReviewSet, string>>().Value;

        (changed.Keeper.ItemId, changed.Reason).ShouldBe((picked.ItemId, KeeperReason.ChosenByUser));
        var reloaded = (await PageAsync(DuplicateKind.Exact, new ReviewFilter(), null, 10)).ShouldHaveSingleItem();
        (reloaded.Keeper.ItemId, reloaded.Reason).ShouldBe((picked.ItemId, KeeperReason.ChosenByUser));

        _ = await Review().SetKeeperAsync(reloaded, reloaded.Suggested.Keeper, Token);
        var restored = (await PageAsync(DuplicateKind.Exact, new ReviewFilter(), null, 10)).ShouldHaveSingleItem();
        (restored.Keeper.ItemId, restored.Reason).ShouldBe((suggested.ItemId, KeeperReason.NotInDownloadsFolder));
    }

    [Fact]
    public async Task keep_an_exact_set_decision_when_another_copy_joins_it()
    {
        var picked = await SeedAsync("/home/ada/Downloads/a.jpg", 100, "hash");
        _ = await SeedAsync("/home/ada/Pictures/a.jpg", 100, "hash");
        var set = (await PageAsync(DuplicateKind.Exact, new ReviewFilter(), null, 10)).ShouldHaveSingleItem();
        _ = await Review().SetKeeperAsync(set, picked, Token);

        _ = await SeedAsync("/home/ada/Backup/a.jpg", 100, "hash");

        var grown = (await PageAsync(DuplicateKind.Exact, new ReviewFilter(), null, 10)).ShouldHaveSingleItem();
        (grown.Photos.Count, grown.Keeper.ItemId, grown.Reason).ShouldBe((3, picked.ItemId, KeeperReason.ChosenByUser));
    }

    [Fact]
    public async Task leave_a_set_marked_not_duplicates_out_of_the_pages_and_totals_unless_asked_for()
    {
        await SeedCopiesAsync("kept", 400, ("/home/ada/Pictures", Ada), ("/home/ada/Backup", Ada));
        await SeedCopiesAsync("dismissed", 300, ("/home/ada/Pictures", Ada), ("/home/ada/Other", Ada), ("/home/ada/More", Ada));
        var dismissed = (await PageAsync(DuplicateKind.Exact, new ReviewFilter(), null, 10)).Single(set => set.Photos.Count == 3);

        var marked = (await Review().MarkNotDuplicatesAsync(dismissed, true, Token)).ShouldBeOfType<Ok<ReviewSet, string>>().Value;

        marked.NotDuplicates.ShouldBeTrue();
        (await PageAsync(DuplicateKind.Exact, new ReviewFilter(), null, 10)).Select(set => set.WastedBytes).ShouldBe([400L]);
        (await TotalsAsync(DuplicateKind.Exact, new ReviewFilter())).ShouldBe(new ReviewTotals(1, 1, 400, 0));
        var shown = await PageAsync(DuplicateKind.Exact, new ReviewFilter(IncludeNotDuplicates: true), null, 10);
        shown.Select(set => (set.WastedBytes, set.NotDuplicates)).ShouldBe([(400L, false), (600L, true)], ignoreOrder: true);
        (await TotalsAsync(DuplicateKind.Exact, new ReviewFilter(IncludeNotDuplicates: true))).ShouldBe(new ReviewTotals(1, 1, 400, 0));

        _ = await Review().MarkNotDuplicatesAsync(shown.Single(set => set.NotDuplicates), false, Token);
        (await TotalsAsync(DuplicateKind.Exact, new ReviewFilter())).ShouldBe(new ReviewTotals(2, 3, 1000, 0));
    }

    [Fact]
    public async Task keep_a_similar_set_decision_through_a_refresh_of_the_pairs()
    {
        _ = await SeedHashedAsync("/p/a.jpg", 0);
        var picked = await SeedHashedAsync("/p/b.jpg", 0b11);
        await RefreshAsync();
        var set = (await PageAsync(DuplicateKind.Similar, new ReviewFilter(), null, 10)).ShouldHaveSingleItem();
        _ = await Review().SetKeeperAsync(set, set.Photos.Single(photo => photo.ItemId == picked.ItemId), Token);
        _ = await Review().MarkNotDuplicatesAsync(set, true, Token);

        (await new SimilarPhotos(temporary.Database).SaveSettingsAsync(new SimilaritySettings(7, 16, 3), Token)).ShouldBeOfType<Ok<SimilaritySettings, string>>();
        await RefreshAsync();

        var kept = (await PageAsync(DuplicateKind.Similar, new ReviewFilter(IncludeNotDuplicates: true), null, 10)).ShouldHaveSingleItem();
        (kept.DecisionKey, kept.NotDuplicates, kept.Keeper.ItemId, kept.Reason).ShouldBe((set.DecisionKey, true, picked.ItemId, KeeperReason.ChosenByUser));
        (await TotalsAsync(DuplicateKind.Similar, new ReviewFilter())).ShouldBe(new ReviewTotals(0, 0, 0, 0));
    }

    [Fact]
    public async Task review_a_similar_set_afresh_once_its_photos_change()
    {
        _ = await SeedHashedAsync("/p/a.jpg", 0);
        _ = await SeedHashedAsync("/p/b.jpg", 0b11);
        await RefreshAsync();
        var set = (await PageAsync(DuplicateKind.Similar, new ReviewFilter(), null, 10)).ShouldHaveSingleItem();
        _ = await Review().MarkNotDuplicatesAsync(set, true, Token);

        _ = await SeedHashedAsync("/p/c.jpg", 0b111);
        await RefreshAsync();

        var grown = (await PageAsync(DuplicateKind.Similar, new ReviewFilter(), null, 10)).ShouldHaveSingleItem();
        (grown.Photos.Count, grown.NotDuplicates).ShouldBe((3, false));
        grown.DecisionKey.ShouldNotBe(set.DecisionKey);
    }

    [Fact]
    public async Task keep_the_sharpest_shot_of_a_burst()
    {
        using var shot = SyntheticPhotos.BurstShot(4, 0, 1600, 1200);
        using var blurred = Blurred(shot);
        var soft = await SeedFileAsync("soft.jpg", SyntheticPhotos.Jpeg(blurred, 95), Noon);
        var sharp = await SeedFileAsync("sharp.jpg", SyntheticPhotos.Jpeg(shot, 80), Noon.AddSeconds(1));
        await RefreshAsync();

        var burst = (await PageAsync(DuplicateKind.Burst, new ReviewFilter(), null, 10)).ShouldHaveSingleItem();

        TestContext.Current.TestOutputHelper?.WriteLine($"soft {soft.Size} bytes, sharp {sharp.Size} bytes");
        (burst.Keeper.ItemId, burst.Reason).ShouldBe((sharp.ItemId, KeeperReason.Sharpest));
    }

    [Fact]
    public async Task keep_the_shot_with_the_best_stored_sharpness_score()
    {
        using var shot = SyntheticPhotos.BurstShot(4, 0, 1600, 1200);
        using var blurred = Blurred(shot);
        var soft = await SeedFileAsync("soft.jpg", SyntheticPhotos.Jpeg(blurred, 95), Noon);
        _ = await SeedFileAsync("sharp.jpg", SyntheticPhotos.Jpeg(shot, 80), Noon.AddSeconds(1));
        await using (var context = temporary.Database.CreateContext())
        {
            _ = await context.Photos.ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.Sharpness, photo => photo.ItemId == soft.ItemId ? 500d : 1d), Token);
        }

        await RefreshAsync();

        var burst = (await PageAsync(DuplicateKind.Burst, new ReviewFilter(), null, 10)).ShouldHaveSingleItem();

        (burst.Keeper.ItemId, burst.Reason).ShouldBe((soft.ItemId, KeeperReason.Sharpest));
    }

    [Fact]
    public async Task keep_every_shot_of_a_burst_until_all_are_scored_and_then_only_the_sharpest()
    {
        var first = await SeedAsync("/p/1.jpg", 100, "1", taken: Noon, pHash: 0, camera: true);
        var second = await SeedAsync("/p/2.jpg", 100, "2", taken: Noon.AddSeconds(1), pHash: 1, camera: true);
        var database = temporary.Database;
        await RefreshAsync();
        var review = new DuplicateReview(database, new ExactDuplicates(database), new SimilarPhotos(database));

        var before = (await review.KeptPathsAsync(Token)).ShouldBeOfType<Ok<IReadOnlySet<string>, string>>().Value;
        await using (var context = database.CreateContext())
        {
            _ = await context.Photos.ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.Sharpness, photo => photo.ItemId == second.ItemId ? 9d : 1d), Token);
        }

        var after = (await review.KeptPathsAsync(Token)).ShouldBeOfType<Ok<IReadOnlySet<string>, string>>().Value;

        before.ShouldBe([first.LocalPath!, second.LocalPath!], ignoreOrder: true);
        after.ShouldBe([second.LocalPath!]);
    }

    [Fact]
    public async Task list_the_accounts_that_hold_photos()
    {
        _ = await SeedAsync("/home/bob/a.jpg", 100, "a", Bob, "Bob");
        _ = await SeedAsync("/home/ada/a.jpg", 100, "a");
        _ = await SeedAsync("/home/ada/b.jpg", 100, "b");

        (await Review().AccountsAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<AccountOption>, string>>().Value.ShouldBe([new AccountOption(Ada, "Ada"), new AccountOption(Bob, "Bob")]);
    }

    public void Dispose()
    {
        temporary.Dispose();
        Directory.Delete(folder, true);
    }

    private static SKBitmap Blurred(SKBitmap bitmap)
    {
        var blurred = new SKBitmap(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(blurred);
        using var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(4, 4) };
        canvas.DrawBitmap(bitmap, 0, 0, paint);

        return blurred;
    }

    private DuplicateReview Review() => new(temporary.Database, new ExactDuplicates(temporary.Database), new SimilarPhotos(temporary.Database));

    private async Task<List<ReviewSet>> PageAsync(DuplicateKind kind, ReviewFilter filter, ReviewSet? after, int take)
        => (await Review().PageAsync(kind, filter, after, take, Token)).ShouldBeOfType<Ok<IReadOnlyList<ReviewSet>, string>>().Value.ToList();

    private async Task<ReviewTotals> TotalsAsync(DuplicateKind kind, ReviewFilter filter)
        => (await Review().TotalsAsync(kind, filter, Token)).ShouldBeOfType<Ok<ReviewTotals, string>>().Value;

    private async Task RefreshAsync() => (await new SimilarPhotos(temporary.Database).RefreshAsync(Token)).ShouldBeOfType<Ok<SimilarityRefresh, string>>();

    private async Task SeedCopiesAsync(string hash, long size, params (string Folder, Guid Account)[] copies)
    {
        foreach (var (copyFolder, account) in copies) _ = await SeedAsync($"{copyFolder}/{hash}.jpg", size, hash, account, account == Bob ? "Bob" : "Ada");
    }

    private async Task<Photo> SeedFileAsync(string name, byte[] jpeg, DateTime taken)
    {
        var path = SyntheticPhotos.Save(Path.Combine(folder, name), jpeg);
        var hashes = PerceptualHash.Compute(path, null).ShouldBeOfType<Ok<PerceptualHashes, PhotoNotProcessed>>().Value;

        return await SeedAsync(path, jpeg.Length, name, taken: taken, pHash: hashes.PHash, camera: true);
    }

    private Task<Photo> SeedHashedAsync(string localPath, long pHash) => SeedAsync(localPath, 100, localPath, pHash: pHash);

    private async Task<Photo> SeedAsync(
        string localPath, long size, string hash, Guid? account = null, string accountName = "Ada", DateTime? taken = null, long? pHash = null, bool camera = false)
    {
        var database = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(),
            AccountId = account ?? Ada,
            AccountName = accountName,
            RelativePath = Path.GetFileName(localPath),
            LocalPath = localPath,
            Size = size,
            LocalHash = hash,
            DateTaken = taken,
            DateTakenEstimated = taken is null ? null : false,
            PHash = pHash,
            PerceptualHashState = pHash is null ? ProcessingState.Pending : ProcessingState.Done,
            CameraMake = camera ? "Canon" : null,
            CameraModel = camera ? "EOS R6" : null
        };
        await using var context = database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }
}
