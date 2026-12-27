using System.Globalization;
using System.Runtime.Versioning;
using AStarDev.CloudSync.IPC;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoAndFileManager.Wallpaper;
using Avalonia;
using Avalonia.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Duplicates;

[SupportedOSPlatform("linux")]
public sealed class DuplicateReviewViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Ada = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly RecordingSaveFilePicker picker = new();
    private readonly TemporaryTrash files = new();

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
        review.TotalsText.ShouldBe("Sets: 1 · Files that could go: 1 · Wasted: 2.5 MB");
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
        review.TotalsText.ShouldBe("Sets: 1 · Files that could go: 1 · Wasted: 100 B");
        var reopened = await ReviewAsync();
        reopened.Sets.Select(set => set.WastedText).ShouldBe(["100 B wasted"]);
        reopened.TotalsText.ShouldBe("Sets: 1 · Files that could go: 1 · Wasted: 100 B");

        reopened.ShowNotDuplicates = true;
        await reopened.RefreshCommand.ExecutionTask!;
        var dismissed = reopened.Sets.Single(set => set.NotDuplicates);
        await reopened.ToggleNotDuplicatesCommand.ExecuteAsync(dismissed);

        (dismissed.NotDuplicates, dismissed.ToggleText).ShouldBe((false, "Not duplicates"));
        reopened.TotalsText.ShouldBe("Sets: 2 · Files that could go: 2 · Wasted: 500 B");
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
        await review.RefreshCommand.ExecutionTask!;
        var bob = review.Sets.Select(set => set.WastedText).ToList();
        review.SelectedAccount = review.Accounts[0];
        await review.RefreshCommand.ExecutionTask!;
        review.FolderFilter = "pictures";
        await review.RefreshCommand.ExecutionTask!;

        bob.ShouldBe(["100 B wasted"]);
        review.Sets.Select(set => set.WastedText).ShouldBe(["400 B wasted"]);
        review.TotalsText.ShouldBe("Sets: 1 · Files that could go: 1 · Wasted: 400 B");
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
        await review.RefreshCommand.ExecutionTask!;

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

        (review.ExportReady, review.ExportText).ShouldBe((true, "Files to remove: 2 · Space freed: 500 B. Nothing is moved or deleted; the list only names them."));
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

        afterPicker.ShouldBe((true, "Files to remove: 1 · Space freed: 400 B. Nothing is moved or deleted; the list only names them."));
        (review.ExportReady, review.ExportText).ShouldBe((false, string.Empty));
    }

    [Fact]
    public async Task move_the_chosen_copies_to_the_trash_once_confirmed_and_show_what_became_of_each()
    {
        var keeper = await SeedFileAsync("Pictures/a.pdf", "same", FileKind.Other);
        var copy = await SeedFileAsync("Downloads/a.pdf", "same", FileKind.Other);
        var stuck = await SeedFileAsync("Downloads/stuck.pdf", "same", FileKind.Other);
        _ = await SeedFileAsync("Pictures/b.txt", "b", FileKind.Other);
        _ = await SeedFileAsync("Downloads/b.txt", "b", FileKind.Other);
        var review = await ReviewAsync();
        var set = review.Sets[0];
        (set.Photos.Single(photo => photo.IsKeeper).Path, set.Photos[0].Tile.OtherType).ShouldBe((keeper, "PDF"));
        review.RequestRemovalCommand.CanExecute(null).ShouldBeFalse();
        foreach (var photo in set.Photos.Where(photo => photo.CanChoose)) photo.IsChosen = true;

        review.RequestRemovalCommand.Execute(null);
        var asked = (review.ConfirmingRemoval, review.RemovalText);
        await review.ConfirmRemovalCommand.ExecuteAsync(null);

        asked.ShouldBe((true, "Files to move to the trash: 2 · Size: 8 B. CloudSync will then delete them from the cloud too."));
        (review.ConfirmingRemoval, review.IsRemoving, review.RemovalText).ShouldBe((false, false, "Moved to the trash: 1 · Left in place: 1"));
        review.RemovalResults.Count.ShouldBe(2);
        review.RemovalResults[0].ShouldStartWith($"{stuck}: not moved: ");
        review.RemovalResults[1].ShouldBe($"{copy}: moved to the trash");
        (File.Exists(keeper), File.Exists(copy), File.Exists(stuck)).ShouldBe((true, false, true));
        set.Photos.Where(photo => photo.IsRemoved).Select(photo => (photo.Path, photo.CanKeep, photo.CanChoose, photo.BlockedText)).ShouldBe([(copy, false, false, "Moved to the trash")]);
        (set.WastedText, review.TotalsText).ShouldBe(("4 B wasted", "Sets: 2 · Files that could go: 2 · Wasted: 5 B"));
    }

    [Fact]
    public async Task drop_a_set_from_the_totals_once_one_copy_is_left_and_not_offer_the_trashed_copy_again()
    {
        _ = await SeedFileAsync("Pictures/a.pdf", "same", FileKind.Other);
        var copy = await SeedFileAsync("Downloads/a.pdf", "same", FileKind.Other);
        var review = await ReviewAsync();
        review.Sets[0].Photos.Single(photo => photo.CanChoose).IsChosen = true;

        review.RequestRemovalCommand.Execute(null);
        await review.ConfirmRemovalCommand.ExecuteAsync(null);

        (review.Sets[0].HasDuplicates, review.TotalsText).ShouldBe((false, "Sets: 0 · Files that could go: 0 · Wasted: 0 B"));
        // The index still lists the copy until CloudSync reports it gone.
        await review.RefreshCommand.ExecuteAsync(null);
        var trashed = review.Sets[0].Photos.Single(photo => photo.Path == copy);
        (trashed.CanChoose, trashed.BlockedText).ShouldBe((false, "Not on this machine, so it cannot be removed"));
    }

    [Fact]
    public async Task move_nothing_when_the_removal_is_cancelled_or_the_choices_change()
    {
        _ = await SeedFileAsync("Pictures/a.pdf", "same", FileKind.Other);
        var copy = await SeedFileAsync("Downloads/a.pdf", "same", FileKind.Other);
        var review = await ReviewAsync();
        var chosen = review.Sets[0].Photos.Single(photo => photo.CanChoose);
        chosen.IsChosen = true;

        review.RequestRemovalCommand.Execute(null);
        review.CancelRemovalCommand.Execute(null);
        await review.ConfirmRemovalCommand.ExecuteAsync(null);
        (review.ConfirmingRemoval, review.RemovalText, chosen.IsChosen).ShouldBe((false, string.Empty, true));
        review.RequestRemovalCommand.Execute(null);
        chosen.IsChosen = false;
        await review.ConfirmRemovalCommand.ExecuteAsync(null);

        (review.ConfirmingRemoval, File.Exists(copy)).ShouldBe((false, true));
        files.Trashed.ShouldBeEmpty();
    }

    [Fact]
    public async Task never_let_the_last_copy_be_chosen()
    {
        _ = await SeedFileAsync("Pictures/a.pdf", "same", FileKind.Other);
        _ = await SeedFileAsync("Downloads/a.pdf", "same", FileKind.Other);
        _ = await SeedFileAsync("Downloads/b.pdf", "same", FileKind.Other);
        var review = await ReviewAsync();
        var set = review.Sets[0];
        foreach (var photo in set.Photos.Where(photo => photo.CanChoose)) photo.IsChosen = true;
        set.Photos.Select(photo => photo.IsChosen).ShouldBe(set.Photos.Select(photo => !photo.IsKeeper));
        var wasChosen = set.Photos.First(photo => photo.IsChosen);

        await review.KeepCommand.ExecuteAsync(wasChosen);

        (wasChosen.IsKeeper, wasChosen.CanChoose, wasChosen.IsChosen).ShouldBe((true, false, false));
        set.Photos.Count(photo => photo.IsChosen).ShouldBe(1);
    }

    [Fact]
    public async Task not_offer_a_copy_that_a_set_of_similar_photos_keeps()
    {
        _ = await SeedFileAsync("Pictures/a.jpg", "same", FileKind.Image, pHash: 0, width: 10);
        _ = await SeedFileAsync("Downloads/a.jpg", "same", FileKind.Image, pHash: 0, width: 10);
        _ = await SeedFileAsync("Pictures/small.jpg", "s", FileKind.Image, pHash: 1, width: 5);
        (await new SimilarPhotos(temporary.Database).RefreshAsync(Token)).ShouldBeOfType<AStarDev.FunctionalParadigm.Ok<SimilarityRefresh, string>>();
        var review = await ReviewAsync();
        review.SelectedKind = review.Kinds[1];
        await review.RefreshCommand.ExecutionTask!;
        var kept = review.Sets[0].Photos.Single(photo => photo.IsKeeper).Path;
        review.Sets[0].Photos.ShouldAllBe(photo => !photo.CanChoose && photo.BlockedText.Length == 0);

        review.SelectedKind = review.Kinds[0];
        await review.RefreshCommand.ExecutionTask!;
        await review.KeepCommand.ExecuteAsync(review.Sets[0].Photos.Single(photo => photo.Path != kept));

        var copy = review.Sets[0].Photos.Single(photo => photo.Path == kept);
        (copy.CanChoose, copy.BlockedText).ShouldBe((false, "Cannot be removed: a set of similar photos or a burst keeps it"));
    }

    [Fact]
    public async Task ignore_changes_to_a_set_while_its_copies_are_being_moved()
    {
        var keeper = await SeedFileAsync("Pictures/a.pdf", "same", FileKind.Other);
        var copy = await SeedFileAsync("Downloads/waits.pdf", "same", FileKind.Other);
        var review = await ReviewAsync();
        var set = review.Sets[0];
        var chosen = set.Photos.Single(photo => photo.CanChoose);
        chosen.IsChosen = true;
        review.RequestRemovalCommand.Execute(null);
        var removal = review.ConfirmRemovalCommand.ExecuteAsync(null);

        await review.KeepCommand.ExecuteAsync(chosen);
        await review.ToggleNotDuplicatesCommand.ExecuteAsync(set);
        var during = (review.IsRemoving, set.NotDuplicates, set.Photos.Single(photo => photo.IsKeeper).Path, review.RequestRemovalCommand.CanExecute(null));
        files.OpenGate();
        await removal;

        during.ShouldBe((true, false, keeper, false));
        (File.Exists(keeper), File.Exists(copy)).ShouldBe((true, false));
    }

    [Fact]
    public async Task not_offer_copies_that_are_not_on_this_machine_nor_any_when_the_keeper_is_not()
    {
        _ = await SeedFileAsync("Pictures/a.pdf", "same", FileKind.Other);
        var gone = await SeedFileAsync("Downloads/a.pdf", "same", FileKind.Other);
        var online = await SeedFileAsync("Downloads/online.pdf", "same", FileKind.Other);
        File.Delete(gone);
        await using (var context = temporary.Database.CreateContext())
        {
            _ = await context.Photos.IgnoreQueryFilters().Where(photo => photo.LocalPath == online)
                .ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.LocalPath, (string?)null).SetProperty(photo => photo.LocalHash, (string?)null), Token);
        }

        var review = await ReviewAsync();

        var missing = review.Sets.ShouldHaveSingleItem().Photos.Single(photo => !photo.IsKeeper);
        (missing.Path, missing.CanChoose, missing.BlockedText).ShouldBe((gone, false, "Not on this machine, so it cannot be removed"));
        review.OnlineOnlyText.ShouldBe("Files stored only online, so in no set and not removable here: 1");
        await review.KeepCommand.ExecuteAsync(missing);
        var other = review.Sets[0].Photos.Single(photo => !photo.IsKeeper);
        (other.CanChoose, other.BlockedText).ShouldBe((false, "Cannot be removed: the copy to keep is not on this machine"));
    }

    [Fact]
    public async Task say_why_copies_cannot_be_removed_on_a_machine_without_a_trash()
    {
        _ = await SeedFileAsync("Pictures/a.pdf", "same", FileKind.Other);
        _ = await SeedFileAsync("Downloads/a.pdf", "same", FileKind.Other);

        var review = await ReviewAsync(remover: new DuplicateRemover(new ProcessRunner(), NullLogger<DuplicateRemover>.Instance, "no-such-tool-for-the-photo-manager"));

        (review.CanRemove, review.RemovalUnavailableText).ShouldBe((false, "Copies cannot be removed here: moving files to the trash needs Linux and the gio tool."));
        review.Sets[0].Photos.ShouldAllBe(photo => !photo.CanChoose);
    }

    public void Dispose()
    {
        files.Dispose();
        temporary.Dispose();
    }

    private async Task<DuplicateReviewViewModel> ReviewAsync(int pageSize = DuplicateReviewViewModel.DefaultPageSize, DuplicateRemover? remover = null)
    {
        var database = await temporary.MigratedAsync();
        var thumbnails = new ThumbnailCache(Path.Combine(Path.GetDirectoryName(database.Path)!, "thumbs"), long.MaxValue, TimeProvider.System);
        var review = new DuplicateReviewViewModel(
            new DuplicateReview(database, new ExactDuplicates(database), new SimilarPhotos(database)), remover ?? files.Remover, thumbnails, English, CultureInfo.GetCultureInfo("en-GB"),
            _ => new FakeImage(), action => action(), picker, pageSize);
        await review.RefreshCommand.ExecuteAsync(null);

        return review;
    }

    private async Task<string> SeedFileAsync(string name, string content, FileKind kind, long? pHash = null, int? width = null)
        => (await SeedAsync(files.Write(name, content), content.Length, content, width: width, height: width, pHash: pHash, kind: kind)).LocalPath!;

    private async Task<Photo> SeedAsync(
        string localPath, long size, string hash, Guid? account = null, string accountName = "Ada", int? width = null, int? height = null, DateTime? taken = null, long? pHash = null,
        FileKind kind = FileKind.Image)
    {
        var database = await temporary.MigratedAsync();
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = account ?? Ada, AccountName = accountName, RelativePath = Path.GetFileName(localPath), LocalPath = localPath, Size = size,
            Kind = kind, LocalHash = hash, Width = width, Height = height, DateTaken = taken, DateTakenEstimated = taken is null ? null : false, PHash = pHash,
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
