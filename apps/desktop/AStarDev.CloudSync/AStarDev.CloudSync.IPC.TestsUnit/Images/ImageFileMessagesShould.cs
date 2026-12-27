using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.IPC.TestsUnit.Images;

public sealed class ImageFileMessagesShould
{
    [Fact]
    public void carry_the_listing_request_across_the_wire()
    {
        var request = new ListImageFiles(Guid.NewGuid(), 1234, 500);

        IpcJson.FromElement<ListImageFiles>(IpcJson.ToElement(request).ShouldSucceed()).ShouldSucceed().ShouldBe(request);
    }

    [Fact]
    public void ask_for_every_file_from_the_first_a_thousand_at_a_time_by_default()
        => new ListImageFiles().ShouldBe(new ListImageFiles(null, null, 1000));

    [Fact]
    public void carry_a_page_of_files_and_removed_items_across_the_wire()
    {
        var when = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var file = new ImageFileView(Guid.NewGuid(), Guid.NewGuid(), "ada@example.com", "Pictures/beach.jpg", "/home/ada/OneDrive/Pictures/beach.jpg", 10, "hash+/=", when.AddDays(-1), when.AddDays(-2), [Guid.NewGuid()]);
        var page = new ImageFilePage([file], [Guid.NewGuid()], file.ItemId, 99, false);

        var read = IpcJson.FromElement<ImageFilePage>(IpcJson.ToElement(page).ShouldSucceed()).ShouldSucceed();

        (read.NextAfterItemId, read.ChangeCursor, read.FullResyncRequired).ShouldBe((page.NextAfterItemId, 99L, false));
        read.RemovedItemIds.ShouldBe(page.RemovedItemIds);
        var copy = read.Files.ShouldHaveSingleItem();
        (copy.ItemId, copy.AccountId, copy.AccountName, copy.RelativePath, copy.LocalPath, copy.Size, copy.LocalHash, copy.ModifiedUtc, copy.FirstSeenUtc)
            .ShouldBe((file.ItemId, file.AccountId, file.AccountName, file.RelativePath, file.LocalPath, 10L, "hash+/=", file.ModifiedUtc, file.FirstSeenUtc));
        copy.TermIds.ShouldBe(file.TermIds);
    }

    [Fact]
    public void carry_the_categories_and_places_of_a_file_across_the_wire()
    {
        var file = new ImageFileView(Guid.NewGuid(), Guid.NewGuid(), "ada", "Paris/beach.jpg", null, 1, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, []) { Categories = ["Photo", "Place"], Places = ["paris"] };

        var copy = IpcJson.FromElement<ImageFileView>(IpcJson.ToElement(file).ShouldSucceed()).ShouldSucceed();

        copy.Categories.ShouldBe(file.Categories);
        copy.Places.ShouldBe(file.Places);
    }

    [Fact]
    public void read_no_categories_or_places_from_a_daemon_that_does_not_send_them()
    {
        var json = System.Text.Json.JsonDocument.Parse(
            """{"itemId":"00000000-0000-0000-0000-000000000001","accountId":"00000000-0000-0000-0000-000000000002","accountName":"ada","relativePath":"a.jpg","localPath":null,"size":1,"localHash":null,"modifiedUtc":"2026-12-11T12:00:00+00:00","firstSeenUtc":"2026-12-11T12:00:00+00:00","termIds":[]}""").RootElement;

        var copy = IpcJson.FromElement<ImageFileView>(json).ShouldSucceed();

        copy.Categories.ShouldBeEmpty();
        copy.Places.ShouldBeEmpty();
        copy.Kind.ShouldBe(FileKind.Image);
    }

    [Fact]
    public void fit_a_full_page_of_user_tags_in_one_message()
    {
        var page = new UserFileTagsView([.. Enumerable.Range(0, new ListUserFileTags().Take).Select(_ => new UserFileTagView(Guid.NewGuid(), Guid.NewGuid()))], true, long.MaxValue);

        var json = IpcJson.ToElement(page).ShouldSucceed();

        System.Text.Encoding.UTF8.GetByteCount(json.GetRawText()).ShouldBeLessThan(1024 * 1024 - 4096);
        IpcJson.FromElement<UserFileTagsView>(json).ShouldSucceed().Tags.ShouldBe(page.Tags);
    }

    [Fact]
    public void keep_paths_out_of_the_text_form_of_a_file()
        => new ImageFileView(Guid.NewGuid(), Guid.NewGuid(), "ada", "secret.jpg", null, 1, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, []).ToString().ShouldNotContain("secret");
}
