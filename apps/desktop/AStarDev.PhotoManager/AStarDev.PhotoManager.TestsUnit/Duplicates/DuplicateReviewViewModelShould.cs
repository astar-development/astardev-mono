using System.Globalization;
using AStarDev.PhotoManager.Application;
using AStarDev.PhotoManager.Duplicates;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Photos;
using AStarDev.PhotoManager.TestsUnit.PhotoIndex;
using Avalonia;
using Avalonia.Media;

namespace AStarDev.PhotoManager.TestsUnit.Duplicates;

public sealed class DuplicateReviewViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Ada = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly RecordingSaveFilePicker picker = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task show_each_set_side_by_side_with_the_suggested_keeper_its_reason_and_each_photos_details()
    {
        _ = await SeedAsync("/home/ada/Downloads/beach.jpg", 2_500_000, "beach", width: 4032, height: 3024, taken: new DateTime(2024, 7, 14, 18, 30, 5));
        _ = await SeedAsync("/home/ada/Pictures/beach.jpg", 2_500_000, "beach", width: 4032, height: 3024, taken: new DateTime(2024, 7, 14, 18, 30, 5));
        _ = await SeedAsync("/home/ada/Pictures/unique.jpg", 900, "unique");

        var review = await ReviewAsync();

        var set = review.Sets.ShouldHaveSingleItem();
        set.KeeperText.ShouldBe("Keep beach.jpg: not in a downloads, messaging, wallpaper or screenshot folder");
        set.WastedText.ShouldBe("2.5 MB wasted");
        set.Photos.Select(photo => (photo.IsKeeper, photo.Resolution, photo.Size, photo.Date, photo.Path, photo.Account)).ShouldBe([
            (false, "4,032 × 3,024", "2.5 MB", "14/07/2024 18:30:05", "/home/ada/Downloads/beach.jpg", "Ada"),
            (true, "4,032 × 3,024", "2.5 MB", "14/07/2024 18:30:05", "/home/ada/Pictures/beach.jpg", "Ada")
        ]);
        review.TotalsText.ShouldBe("Sets: 1 · Photos that could go: 1 · Wasted: 2.5 MB");
    }

    [Fact]
    public async Task let_the_user_change_the_keeper_and_remember_it()
    {
        _ = await SeedAsync("/home/ada/Downloads/a.jpg", 100, "hash");
        _ = await SeedAsync("/home/ada/Pictures/a.jpg", 100, "hash");
        var review = await ReviewAsync();
        var downloaded = review.Sets[0].Photos[0];

        await review.KeepCommand.ExecuteAsync(downloaded);

        review.Sets[0].Photos.Select(photo => photo.IsKeeper).ShouldBe([true, false]);
        review.Sets[0].KeeperText.ShouldBe("Keep a.jpg: chosen by you");
        var reopened = await ReviewAsync();
        reopened.Sets[0].Photos.Select(photo => photo.IsKeeper).ShouldBe([true, false]);
        reopened.Sets[0].KeeperText.ShouldBe("Keep a.jpg: chosen by you");
    }

    [Fact]
    public async Task let_the_user_mark_a_set_not_duplicates_leaving_it_out_of_the_totals_and_remember_it()
    {
        _ = await SeedAsync("/home/ada/Pictures/a.jpg", 400, "a");
        _ = await SeedAsync("/home/ada/Backup/a.jpg", 400, "a");
        _ = await SeedAsync("/home/ada/Pictures/b.jpg", 100, "b");
        _ = await SeedAsync("/home/ada/Backup/b.jpg", 100, "b");
        var review = await ReviewAsync();

        await review.ToggleNotDuplicatesCommand.ExecuteAsync(review.Sets[0]);

        (review.Sets.Count, review.Sets[0].NotDuplicates, review.Sets[0].ToggleText).ShouldBe((2, true, "Duplicates after all"));
        review.TotalsText.ShouldBe("Sets: 1 · Photos that could go: 1 · Wasted: 100 B");
        var reopened = await ReviewAsync();
        reopened.Sets.Select(set => set.WastedText).ShouldBe(["100 B wasted"]);
        reopened.TotalsText.ShouldBe("Sets: 1 · Photos that could go: 1 · Wasted: 100 B");

        reopened.ShowNotDuplicates = true;
        await reopened.RefreshCommand.ExecuteAsync(null);
        var dismissed = reopened.Sets.Single(set => set.NotDuplicates);
        await reopened.ToggleNotDuplicatesCommand.ExecuteAsync(dismissed);

        (dismissed.NotDuplicates, dismissed.ToggleText).ShouldBe((false, "Not duplicates"));
        reopened.TotalsText.ShouldBe("Sets: 2 · Photos that could go: 2 · Wasted: 500 B");
    }

    [Fact]
    public async Task narrow_the_sets_to_an_account_and_a_folder()
    {
        _ = await SeedAsync("/home/ada/Pictures/a.jpg", 400, "a");
        _ = await SeedAsync("/home/ada/Backup/a.jpg", 400, "a");
        _ = await SeedAsync("/home/bob/Camera Roll/b.jpg", 100, "b", Bob, "Bob");
        _ = await SeedAsync("/home/bob/Backup/b.jpg", 100, "b", Bob, "Bob");
        var review = await ReviewAsync();
        review.Accounts.Select(account => account.Name).ShouldBe(["All accounts", "Ada", "Bob"]);

        review.SelectedAccount = review.Accounts[2];
        await review.RefreshCommand.ExecuteAsync(null);
        var bob = review.Sets.Select(set => set.WastedText).ToList();
        review.SelectedAccount = review.Accounts[0];
        review.FolderFilter = "pictures";
        await review.RefreshCommand.ExecuteAsync(null);

        bob.ShouldBe(["100 B wasted"]);
        review.Sets.Select(set => set.WastedText).ShouldBe(["400 B wasted"]);
        review.TotalsText.ShouldBe("Sets: 1 · Photos that could go: 1 · Wasted: 400 B");
    }

    [Fact]
    public async Task switch_between_exact_copies_similar_photos_and_bursts()
    {
        _ = await SeedAsync("/p/a.jpg", 100, "a", pHash: 0);
        _ = await SeedAsync("/p/b.jpg", 100, "b", pHash: 0b11);
        (await new SimilarPhotos(temporary.Database).RefreshAsync(Token)).ShouldBeOfType<AStarDev.FunctionalParadigm.Ok<SimilarityRefresh, string>>();
        var review = await ReviewAsync();
        review.Kinds.Select(kind => kind.Name).ShouldBe(["Exact copies", "Similar photos", "Bursts"]);
        review.Sets.ShouldBeEmpty();
        review.MessageText.ShouldBe("No duplicates found");

        review.SelectedKind = review.Kinds[1];
        await review.RefreshCommand.ExecuteAsync(null);

        review.Sets.ShouldHaveSingleItem().Photos.Count.ShouldBe(2);
        review.MessageText.ShouldBeEmpty();
    }

    [Fact]
    public async Task load_further_pages_until_none_are_left()
    {
        for (var set = 1; set <= 3; set++)
        {
            _ = await SeedAsync($"/p/{set}/a.jpg", set * 100, $"hash-{set}");
            _ = await SeedAsync($"/p/{set}/b.jpg", set * 100, $"hash-{set}");
        }

        var review = await ReviewAsync(pageSize: 2);
        review.HasMore.ShouldBeTrue();
        await review.LoadMoreCommand.ExecuteAsync(null);

        review.Sets.Select(set => set.WastedText).ShouldBe(["300 B wasted", "200 B wasted", "100 B wasted"]);
        review.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task show_the_files_and_bytes_to_remove_before_asking_where_to_save_the_removal_list()
    {
        _ = await SeedAsync("/home/ada/Pictures/a.jpg", 400, "a");
        _ = await SeedAsync("/home/ada/Downloads/a.jpg", 400, "a");
        _ = await SeedAsync("/home/ada/Pictures/b.jpg", 100, "b");
        _ = await SeedAsync("/home/ada/Downloads/b.jpg", 100, "b");
        var review = await ReviewAsync();

        await review.PrepareExportCommand.ExecuteAsync(null);

        (review.ExportReady, review.ExportText).ShouldBe((true, "Photos to remove: 2 · Space freed: 500 B. Nothing is moved or deleted; the list only names them."));
        picker.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task save_the_removal_list_where_the_user_chooses()
    {
        _ = await SeedAsync("/home/ada/Pictures/a.jpg", 400, "a");
        _ = await SeedAsync("/home/ada/Downloads/a.jpg", 400, "a");
        var path = Path.Combine(Path.GetDirectoryName((await temporary.MigratedAsync()).Path)!, "removal.csv");
        picker.Chosen = path;
        var review = await ReviewAsync();
        await review.PrepareExportCommand.ExecuteAsync(null);

        await review.SaveExportCommand.ExecuteAsync(null);

        picker.Asked.ShouldBe([("Save the duplicate removal list", "duplicate-removal-list.csv")]);
        (await File.ReadAllTextAsync(path, Token)).ShouldBe(
            "Path,Account,Size,SetType,KeeperPath,Reason\r\n/home/ada/Downloads/a.jpg,Ada,400,Exact,/home/ada/Pictures/a.jpg,NotInDownloadsFolder\r\n");
        (review.ExportReady, review.ExportText).ShouldBe((false, $"Removal list saved to {path}"));
    }

    [Fact]
    public async Task save_nothing_when_the_user_closes_the_picker_or_cancels_the_export()
    {
        _ = await SeedAsync("/home/ada/Pictures/a.jpg", 400, "a");
        _ = await SeedAsync("/home/ada/Downloads/a.jpg", 400, "a");
        var review = await ReviewAsync();
        await review.PrepareExportCommand.ExecuteAsync(null);

        await review.SaveExportCommand.ExecuteAsync(null);
        var afterPicker = (review.ExportReady, review.ExportText);
        review.CancelExportCommand.Execute(null);

        afterPicker.ShouldBe((true, "Photos to remove: 1 · Space freed: 400 B. Nothing is moved or deleted; the list only names them."));
        (review.ExportReady, review.ExportText).ShouldBe((false, string.Empty));
    }

    public void Dispose() => temporary.Dispose();

    private async Task<DuplicateReviewViewModel> ReviewAsync(int pageSize = DuplicateReviewViewModel.DefaultPageSize)
    {
        var database = await temporary.MigratedAsync();
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetDirectoryName(database.Path)!, "thumbs"), long.MaxValue, TimeProvider.System);
        var review = new DuplicateReviewViewModel(
            new DuplicateReview(database, new ExactDuplicates(database), new SimilarPhotos(database)), thumbnails, English, CultureInfo.GetCultureInfo("en-GB"),
            _ => new FakeImage(), action => action(), picker, pageSize);
        await review.RefreshCommand.ExecuteAsync(null);

        return review;
    }

    private async Task<Photo> SeedAsync(
        string localPath, long size, string hash, Guid? account = null, string accountName = "Ada", int? width = null, int? height = null, DateTime? taken = null, long? pHash = null)
    {
        var database = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = account ?? Ada, AccountName = accountName, RelativePath = Path.GetFileName(localPath), LocalPath = localPath, Size = size,
            LocalHash = hash, Width = width, Height = height, DateTaken = taken, DateTakenEstimated = taken is null ? null : false, PHash = pHash,
            PerceptualHashState = pHash is null ? ProcessingState.Pending : ProcessingState.Done
        };
        await using var context = database.CreateContext();
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo;
    }

    private sealed class RecordingSaveFilePicker : ISaveFilePicker
    {
        public List<(string Title, string SuggestedName)> Asked { get; } = [];

        public string? Chosen { get; set; }

        public Task<string?> PickSaveFileAsync(string title, string suggestedName, CancellationToken cancellationToken)
        {
            Asked.Add((title, suggestedName));

            return Task.FromResult(Chosen);
        }
    }

    private sealed class FakeImage : IImage
    {
        public Size Size => new(1, 1);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
        }
    }
}
