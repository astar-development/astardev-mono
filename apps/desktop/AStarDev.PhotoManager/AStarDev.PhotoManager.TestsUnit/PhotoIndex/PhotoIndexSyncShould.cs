using AStarDev.CloudSync.IPC;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.TestsUnit.Daemon;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoManager.TestsUnit.PhotoIndex;

public sealed class PhotoIndexSyncShould : IDisposable
{
    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeDaemon daemon = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FakeImageLibrary Images => daemon.Images;

    [Fact]
    public async Task report_the_root_sqlite_error_for_sync_failures()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM MissingTable";
        var sqliteFailure = await Should.ThrowAsync<SqliteException>(async () =>
        {
            _ = await command.ExecuteReaderAsync(Token);
        });
        var failure = new DbUpdateException("An error occurred while saving the entity changes.", sqliteFailure);

        PhotoIndexSync.ExceptionReason(failure).ShouldBe(
            $"SQLite error {sqliteFailure.SqliteErrorCode} (extended {sqliteFailure.SqliteExtendedErrorCode}): {sqliteFailure.Message}");
    }

    [Fact]
    public async Task index_every_image_file_page_by_page_on_the_first_sync()
    {
        var files = Enumerable.Range(1, 5).Select(number => Images.Add($"Pictures/{number}.jpg")).ToList();
        Images.PageSize = 2;

        var status = await (await SyncAsync()).RunAsync(Token);

        status.ShouldBe(new PhotoIndexStatus(PhotoIndexState.UpToDate, 5, null));
        Images.Asked.Select(query => (query.AfterItemId, query.SinceChange)).ShouldBe([(null, null), (Images.Files[1].ItemId, null), (Images.Files[3].ItemId, null)]);
        var photos = await temporary.PhotosAsync();
        photos.Select(photo => photo.ItemId).ShouldBe(files.Select(file => file.ItemId), ignoreOrder: true);
        var first = photos[0];
        var listed = files[0];
        (first.AccountId, first.AccountName, first.RelativePath, first.LocalPath, first.Size, first.LocalHash, first.ModifiedUtc, first.FirstSeenUtc)
            .ShouldBe((listed.AccountId, listed.AccountName, listed.RelativePath, listed.LocalPath, listed.Size, listed.LocalHash, listed.ModifiedUtc, listed.FirstSeenUtc));
        first.TermIds.ShouldBe(listed.TermIds);
        (first.MetadataState, first.PerceptualHashState).ShouldBe((ProcessingState.Pending, ProcessingState.Pending));
        daemon.StatisticsAsked.ShouldBeEmpty();
    }

    [Fact]
    public async Task list_videos_too_and_mark_them_as_videos()
    {
        _ = Images.Add("Pictures/beach.jpg");
        _ = Images.Add("Videos/surf.MOV");

        _ = await (await SyncAsync()).RunAsync(Token);

        Images.Asked.ShouldAllBe(query => query.IncludeVideos);
        (await temporary.PhotosAsync()).Select(photo => (photo.RelativePath, photo.IsVideo)).ShouldBe([("Pictures/beach.jpg", false), ("Videos/surf.MOV", true)], ignoreOrder: true);
    }

    [Fact]
    public async Task index_other_files_without_showing_or_counting_them_as_photos()
    {
        _ = Images.Add("Pictures/beach.jpg");
        _ = Images.Add("Videos/surf.mp4", kind: FileKind.Video);
        _ = Images.Add("Documents/tax.pdf", kind: FileKind.Other);

        var status = await (await SyncAsync()).RunAsync(Token);

        Images.Asked.ShouldAllBe(query => query.IncludeOtherFiles);
        status.Indexed.ShouldBe(2);
        (await temporary.PhotosAsync()).Select(photo => photo.RelativePath).ShouldBe(["Pictures/beach.jpg", "Videos/surf.mp4"]);
        (await EveryFileAsync()).ShouldBe([("Documents/tax.pdf", FileKind.Other), ("Pictures/beach.jpg", FileKind.Image), ("Videos/surf.mp4", FileKind.Video)]);
    }

    [Fact]
    public async Task change_and_drop_other_files_like_photos()
    {
        var moved = Images.Add("Documents/moved.pdf", kind: FileKind.Other);
        var removed = Images.Add("Documents/removed.pdf", kind: FileKind.Other);
        var forgotten = Images.Add("Documents/forgotten.pdf", kind: FileKind.Other);
        var sync = await SyncAsync();
        _ = await sync.RunAsync(Token);
        Images.Put(moved with { RelativePath = "Archive/moved.pdf" });
        Images.Remove(removed.ItemId);

        _ = await sync.RunAsync(Token);
        var afterChanges = await EveryFileAsync();
        Images.RemoveAndForget(forgotten.ItemId);
        _ = await sync.RunAsync(Token);

        afterChanges.ShouldBe([("Archive/moved.pdf", FileKind.Other), ("Documents/forgotten.pdf", FileKind.Other)]);
        (await EveryFileAsync()).ShouldBe([("Archive/moved.pdf", FileKind.Other)]);
    }

    [Fact]
    public async Task forget_what_it_learned_about_a_photo_renamed_to_another_kind_of_file_and_start_afresh_when_it_is_renamed_back()
    {
        var file = Images.Add("Pictures/beach.jpg");
        var sync = await SyncAsync();
        _ = await sync.RunAsync(Token);
        await MarkEveryPhotoProcessedAsync();
        await using (var context = temporary.Database.CreateContext())
        {
            _ = context.PhotoTags.Add(new PhotoTag { ItemId = file.ItemId, Category = "Scene", Term = "beach" });
            _ = await context.SaveChangesAsync(Token);
        }

        Images.Put(file with { RelativePath = "Pictures/beach.bak", Kind = FileKind.Other });
        var hidden = await sync.RunAsync(Token);
        await using (var context = temporary.Database.CreateContext()) (await context.PhotoTags.CountAsync(Token)).ShouldBe(0);
        Images.Put(file);
        _ = await sync.RunAsync(Token);

        hidden.Indexed.ShouldBe(0);
        (await temporary.PhotosAsync()).ShouldHaveSingleItem().MetadataState.ShouldBe(ProcessingState.Pending);
    }

    [Fact]
    public async Task list_every_file_once_after_the_upgrade_and_keep_what_it_knew_about_each_photo()
    {
        var photo = Images.Add("Pictures/beach.jpg");
        var video = Images.Add("Videos/surf.mp4", kind: FileKind.Video);
        _ = Images.Add("Documents/tax.pdf", kind: FileKind.Other);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(temporary.Database.Path)!);
        await using (var old = temporary.Database.CreateContext())
        {
            await old.GetService<IMigrator>().MigrateAsync("20261218201651_RegroupUnnamedPeople", cancellationToken: Token);
            foreach (var (file, isVideo) in new[] { (photo, 0), (video, 1) })
            {
                await TemporaryPhotoDatabase.InsertBeforeUpgradeAsync(old, file.ItemId, file.RelativePath, new()
                {
                    ["AccountId"] = file.AccountId.ToString().ToUpperInvariant(), ["LocalHash"] = file.LocalHash!, ["IsVideo"] = isVideo, ["MetadataState"] = "Done", ["CameraModel"] = "X100"
                });
            }

            _ = old.PhotoMarks.Add(new PhotoMark { ItemId = photo.ItemId, Favourite = true });
            _ = await old.SaveChangesAsync(Token);
            _ = await old.Database.ExecuteSqlAsync($"INSERT INTO SyncState (Id, ChangeCursor, RunNumber) VALUES (1, {Images.Counter}, 3)", Token);
        }

        var sync = await SyncAsync();
        var upgraded = await EveryFileAsync();
        _ = await sync.RunAsync(Token);
        _ = await sync.RunAsync(Token);

        upgraded.ShouldBe([("Pictures/beach.jpg", FileKind.Image), ("Videos/surf.mp4", FileKind.Video)]);
        Images.Asked.Select(query => query.SinceChange).ShouldBe([null, Images.Counter]);
        (await EveryFileAsync()).Count.ShouldBe(3);
        (await temporary.PhotosAsync()).ShouldAllBe(kept => kept.MetadataState == ProcessingState.Done && kept.CameraModel == "X100");
        await using var context = temporary.Database.CreateContext();
        (await context.PhotoMarks.SingleAsync(Token)).Favourite.ShouldBeTrue();
    }

    [Fact]
    public async Task store_each_photos_categories_and_places_and_follow_their_changes()
    {
        var file = Images.Add("Paris/beach.jpg");
        Images.Put(file with { Categories = ["Photo", "Place"], Places = ["paris"] });
        var sync = await SyncAsync();
        _ = await sync.RunAsync(Token);
        Images.Put(file with { Categories = ["Document"], Places = [] });

        var before = (await temporary.PhotosAsync()).ShouldHaveSingleItem();
        _ = await sync.RunAsync(Token);
        var after = (await temporary.PhotosAsync()).ShouldHaveSingleItem();

        before.Categories.ShouldBe(["Photo", "Place"]);
        before.Places.ShouldBe(["paris"]);
        after.Categories.ShouldBe(["Document"]);
        after.Places.ShouldBeEmpty();
    }

    [Fact]
    public async Task ask_only_for_changes_since_the_first_page_of_the_previous_sync()
    {
        var changed = Images.Add("Pictures/old-name.jpg");
        _ = Images.Add("Pictures/b.jpg");
        Images.PageSize = 1;
        var cursorOfFirstPage = Images.Counter;
        Images.AfterFirstPage = () => Images.Add("Pictures/added-during-the-listing.jpg");
        var sync = await SyncAsync();
        _ = await sync.RunAsync(Token);
        Images.Put(changed with { RelativePath = "Pictures/new-name.jpg" });
        _ = Images.Add("Pictures/new.jpg");
        Images.Asked.Clear();

        var status = await sync.RunAsync(Token);

        Images.Asked.ShouldNotBeEmpty();
        Images.Asked.ShouldAllBe(query => query.SinceChange == cursorOfFirstPage);
        status.State.ShouldBe(PhotoIndexState.UpToDate);
        (await temporary.PhotosAsync()).Select(photo => photo.RelativePath)
            .ShouldBe(["Pictures/added-during-the-listing.jpg", "Pictures/b.jpg", "Pictures/new-name.jpg", "Pictures/new.jpg"]);
    }

    [Fact]
    public async Task mark_a_photo_whose_hash_changed_for_processing_again()
    {
        var edited = Images.Add("Pictures/edited.jpg", "hash-1");
        var moved = Images.Add("Pictures/moved.jpg", "hash-2");
        var sync = await SyncAsync();
        _ = await sync.RunAsync(Token);
        await MarkEveryPhotoProcessedAsync();
        Images.Put(edited with { LocalHash = "hash-3" });
        Images.Put(moved with { RelativePath = "Pictures/moved-again.jpg" });

        _ = await sync.RunAsync(Token);

        var photos = (await temporary.PhotosAsync()).ToDictionary(photo => photo.ItemId);
        var reprocessed = photos[edited.ItemId];
        (reprocessed.LocalHash, reprocessed.MetadataState, reprocessed.MetadataFailure, reprocessed.PerceptualHashState, reprocessed.PerceptualHashFailure, reprocessed.PairsFound)
            .ShouldBe(("hash-3", ProcessingState.Pending, null, ProcessingState.Pending, null, false));
        var kept = photos[moved.ItemId];
        (kept.RelativePath, kept.MetadataState, kept.PerceptualHashState, kept.PairsFound).ShouldBe(("Pictures/moved-again.jpg", ProcessingState.Failed, ProcessingState.Done, true));
    }

    [Fact]
    public async Task drop_a_removed_item()
    {
        var removed = Images.Add("Pictures/removed.jpg");
        var kept = Images.Add("Pictures/kept.jpg");
        var sync = await SyncAsync();
        _ = await sync.RunAsync(Token);
        Images.Remove(removed.ItemId);

        var status = await sync.RunAsync(Token);

        (await temporary.PhotosAsync()).ShouldHaveSingleItem().ItemId.ShouldBe(kept.ItemId);
        status.Indexed.ShouldBe(1);
    }

    [Fact]
    public async Task list_everything_again_and_drop_what_it_did_not_see_when_the_daemon_asks_for_a_full_resync()
    {
        var forgotten = Images.Add("Pictures/forgotten.jpg");
        var kept = Images.Add("Pictures/kept.jpg");
        var sync = await SyncAsync();
        _ = await sync.RunAsync(Token);
        Images.RemoveAndForget(forgotten.ItemId);
        Images.Asked.Clear();

        var status = await sync.RunAsync(Token);

        Images.Asked.Select(query => query.SinceChange).ShouldBe([2, null]);
        status.ShouldBe(new PhotoIndexStatus(PhotoIndexState.UpToDate, 1, null));
        (await temporary.PhotosAsync()).ShouldHaveSingleItem().ItemId.ShouldBe(kept.ItemId);
        Images.Asked.Clear();
        _ = await sync.RunAsync(Token);
        Images.Asked.ShouldHaveSingleItem().SinceChange.ShouldBe(Images.Counter);
    }

    [Fact]
    public async Task carry_on_after_a_restart_from_the_last_page_it_committed()
    {
        _ = Enumerable.Range(1, 4).Select(number => Images.Add($"Pictures/{number}.jpg")).ToList();
        var cursorOfFirstPage = Images.Counter;
        Images.PageSize = 1;
        Images.FailOnQuery = 3;
        var interrupted = await (await SyncAsync()).RunAsync(Token);
        Images.Asked.Clear();
        Images.FailOnQuery = null;

        var restarted = await SyncAsync();
        var status = await restarted.RunAsync(Token);

        interrupted.ShouldBe(new PhotoIndexStatus(PhotoIndexState.Failed, 2, null, "The listing failed."));
        Images.Asked[0].ShouldBe(new ListImageFiles(Images.Files[1].ItemId, null, IncludeVideos: true, IncludeOtherFiles: true));
        status.ShouldBe(new PhotoIndexStatus(PhotoIndexState.UpToDate, 4, null));
        (await temporary.PhotosAsync()).Count.ShouldBe(4);
        Images.Asked.Clear();
        _ = await restarted.RunAsync(Token);
        Images.Asked[0].SinceChange.ShouldBe(cursorOfFirstPage);
    }

    [Fact]
    public async Task report_the_daemon_unavailable_and_keep_what_it_has()
    {
        _ = Images.Add("Pictures/a.jpg");
        var sync = await SyncAsync();
        _ = await sync.RunAsync(Token);
        daemon.Reachable = false;
        PhotoIndexStatus? reported = null;
        sync.StatusChanged += status => reported = status;

        var status = await sync.RunAsync(Token);

        status.ShouldBe(new PhotoIndexStatus(PhotoIndexState.Unavailable, 1, null));
        reported.ShouldBe(status);
        sync.Status.ShouldBe(status);
        (await temporary.PhotosAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task show_the_indexed_count_only_when_the_daemon_cannot_count_the_images()
    {
        _ = Images.Add("Pictures/a.jpg");
        daemon.StatisticsFailure = "No statistics.";

        var status = await (await SyncAsync()).RunAsync(Token);

        status.ShouldBe(new PhotoIndexStatus(PhotoIndexState.UpToDate, 1, null));
    }

    [Fact]
    public async Task close_the_connection_it_opens()
    {
        _ = await (await SyncAsync()).RunAsync(Token);

        daemon.Disposals.ShouldBe(1);
    }

    [Fact]
    public async Task sync_on_start_then_every_interval_until_stopped_trying_again_while_the_daemon_is_down()
    {
        daemon.Reachable = false;
        _ = Images.Add("Pictures/a.jpg");
        var time = new FakeTimeProvider();
        var sync = new PhotoIndexSync(temporary.Database, () => daemon, TimeSpan.FromMinutes(5), time, NullLogger<PhotoIndexSync>.Instance);

        await sync.StartAsync(Token);
        await WaitForAsync(() => sync.Status.State == PhotoIndexState.Unavailable);
        daemon.Reachable = true;
        time.Advance(TimeSpan.FromMinutes(5));
        await WaitForAsync(() => sync.Status.State == PhotoIndexState.UpToDate);
        await sync.StopAsync(Token);

        sync.Status.Indexed.ShouldBe(1);
        sync.ExecuteTask.ShouldNotBeNull().IsCompletedSuccessfully.ShouldBeTrue();
    }

    [Fact]
    public async Task try_again_soon_while_the_daemon_is_down()
    {
        daemon.Reachable = false;
        _ = Images.Add("Pictures/a.jpg");
        var time = new FakeTimeProvider();
        var sync = new PhotoIndexSync(temporary.Database, () => daemon, TimeSpan.FromMinutes(5), time, NullLogger<PhotoIndexSync>.Instance);

        await sync.StartAsync(Token);
        await WaitForAsync(() => sync.Status.State == PhotoIndexState.Unavailable);
        daemon.Reachable = true;
        // The status is reported just before the retry timer is set, so one jump could come too early; these steps never add up to the normal interval.
        await WaitForAsync(() =>
        {
            time.Advance(TimeSpan.FromMilliseconds(500));
            return sync.Status.State == PhotoIndexState.UpToDate;
        });
        await sync.StopAsync(Token);

        sync.Status.Indexed.ShouldBe(1);
    }

    [Fact]
    public async Task wait_for_other_writers_rather_than_fail_when_they_keep_committing_while_it_indexes_a_page()
    {
        _ = Images.Add("Pictures/beach.jpg");
        var sync = await SyncAsync();
        await using var writer = new SqliteConnection($"Data Source={temporary.Database.Path}");
        await writer.OpenAsync(Token);
        await ExecuteAsync("BEGIN IMMEDIATE");
        await ExecuteAsync("INSERT INTO Settings (Key, Value) VALUES (lower(hex(randomblob(16))), 'value')");

        var syncing = Task.Run(() => sync.RunAsync(Token), Token);
        for (var round = 0; round < 6; round++)
        {
            await Task.Delay(200, Token);
            await ExecuteAsync("COMMIT");
            await ExecuteAsync("BEGIN IMMEDIATE");
            await ExecuteAsync("INSERT INTO Settings (Key, Value) VALUES (lower(hex(randomblob(16))), 'value')");
        }

        await ExecuteAsync("COMMIT");

        (await syncing).ShouldBe(new PhotoIndexStatus(PhotoIndexState.UpToDate, 1, null));

        async Task ExecuteAsync(string sql)
        {
            await using var command = writer.CreateCommand();
            command.CommandText = sql;
            _ = await command.ExecuteNonQueryAsync(Token);
        }
    }

    public void Dispose() => temporary.Dispose();

    private async Task<PhotoIndexSync> SyncAsync()
        => new(await temporary.MigratedAsync(), () => daemon, PhotoIndexSync.DefaultInterval, TimeProvider.System, NullLogger<PhotoIndexSync>.Instance);

    private async Task<List<(string Path, FileKind Kind)>> EveryFileAsync()
    {
        await using var context = temporary.Database.CreateContext();

        return (await context.Photos.IgnoreQueryFilters().OrderBy(file => file.RelativePath).ToListAsync(Token)).ConvertAll(file => (file.RelativePath, file.Kind));
    }

    private async Task MarkEveryPhotoProcessedAsync()
    {
        await using var context = temporary.Database.CreateContext();
        foreach (var photo in context.Photos)
        {
            (photo.MetadataState, photo.MetadataFailure, photo.PerceptualHashState, photo.PerceptualHashFailure) = (ProcessingState.Failed, "Unreadable.", ProcessingState.Done, null);
            photo.PairsFound = true;
        }

        _ = await context.SaveChangesAsync(Token);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500 && !condition(); attempt++) await Task.Delay(10, Token);

        condition().ShouldBeTrue();
    }
}
