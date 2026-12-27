using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using static AStarDev.CloudSync.Persistence.TestsUnit.ClassificationTestData;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class ImageFileStoreShould
{
    private static readonly DateTimeOffset LongAgo = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] Images = ["jpg", "png"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_only_image_files_in_item_id_order_a_page_at_a_time()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var images = new List<ItemId>();
        foreach (var path in new[] { "a.jpg", "b.JPG", "c.png", "d.jpg", "e.png" }) images.Add(await AddAsync(host, job, path, local: 1));
        await AddAsync(host, job, "notes.txt", local: 1);
        await AddAsync(host, job, "Pictures.jpg", local: 1, type: ItemType.Folder);

        var first = await ListAsync(host, Criteria(take: 2));
        var second = await ListAsync(host, Criteria(take: 2) with { After = Option.Some(first.Entries[^1].ItemId) });
        var third = await ListAsync(host, Criteria(take: 2) with { After = Option.Some(second.Entries[^1].ItemId) });

        (first.HasMore, second.HasMore, third.HasMore).ShouldBe((true, true, false));
        first.Entries.Concat(second.Entries).Concat(third.Entries).Select(entry => entry.ItemId).ShouldBe(images.OrderBy(id => id.Value.ToString().ToUpperInvariant(), StringComparer.Ordinal));
        third.Entries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task list_every_file_except_the_named_extensions_when_asked()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var others = new List<ItemId> { await AddAsync(host, job, "notes.txt", local: 1), await AddAsync(host, job, "README", local: 1) };
        var image = await AddAsync(host, job, "a.JPG", local: 1);
        await AddAsync(host, job, "Folder", local: 1, type: ItemType.Folder);
        await AddAsync(host, job, "gone.txt", local: ILocalObservationStore.DeletedSize);

        var withoutImages = await ListAsync(host, Criteria() with { AllExcept = true });
        var everything = await ListAsync(host, Criteria() with { Extensions = [], AllExcept = true });

        withoutImages.Entries.Select(entry => entry.ItemId).ShouldBe(others, ignoreOrder: true);
        everything.Entries.Select(entry => entry.ItemId).ShouldBe([.. others, image], ignoreOrder: true);
    }

    [Fact]
    public async Task page_through_the_user_links_of_stored_files_with_their_total()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var (first, second) = (await AddAsync(host, job, "a.jpg", local: 1), await AddAsync(host, job, "notes.txt", local: 1));
        var gone = await AddAsync(host, job, "gone.jpg", local: ILocalObservationStore.DeletedSize);
        var category = await AddCategoryAsync(host, "Place", Token);
        var beach = await AddTermAsync(host, category.Id, "beach", Token);
        var sea = await AddTermAsync(host, category.Id, "sea", Token);
        var store = host.Services.GetRequiredService<IFileClassificationStore>();
        var expected = new List<UserFileLink> { new(first, beach.Id), new(first, sea.Id), new(second, beach.Id) };
        foreach (var link in expected.Append(new UserFileLink(gone, beach.Id))) Ok(await store.AssignUserLinkAsync(link.ItemId, link.TermId, Token));
        Ok(await store.ReplaceAutoLinksAsync([new ItemTermLinks(second, [sea.Id])], Token));

        var page = Ok(await store.ListUserLinksAsync(Option.None<UserFileLink>(), 2, Token));
        var rest = Ok(await store.ListUserLinksAsync(Option.Some(page.Links[^1]), 2, Token));

        (page.Links.Count, page.HasMore, page.Total).ShouldBe((2, true, Option.Some(3L)));
        (rest.Links.Count, rest.HasMore, rest.Total).ShouldBe((1, false, Option.None<long>()));
        page.Links.Concat(rest.Links).ShouldBe(expected.OrderBy(link => $"{link.ItemId.Value}{link.TermId.Value}".ToUpperInvariant(), StringComparer.Ordinal));
    }

    [Fact]
    public async Task carry_the_account_paths_size_local_hash_dates_and_active_terms_of_each_file()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var item = await AddAsync(host, job, "Pictures/beach.jpg", local: 10, remote: 20, hash: "local-hash", created: LongAgo.AddDays(-3), modified: LongAgo.AddDays(-1));
        var category = await AddCategoryAsync(host, "Place", Token);
        var beach = await AddTermAsync(host, category.Id, "beach", Token);
        var ignored = await AddTermAsync(host, category.Id, "sea", Token);
        await LinkAsync(host, item, beach.Id, ignored.Id);
        Ok(await host.Services.GetRequiredService<ITermStore>().UpdateAsync(ignored with { Status = TermStatus.Ignored }, Token));

        var file = (await ListAsync(host, Criteria())).Entries.ShouldHaveSingleItem().File.ShouldBeOfType<Option<ListedImageFile>.Some>().Value;

        (file.AccountId, file.AccountName, file.Path.Value, file.LocalRootPath, file.IsOnDisk, file.Size).ShouldBe((job.AccountId, "ada@example.com", "Pictures/beach.jpg", job.LocalRootPath, true, 10L));
        (file.LocalHash, file.ModifiedUtc, file.FirstSeenUtc).ShouldBe((Option.Some("local-hash"), LongAgo.AddDays(-1), LongAgo.AddDays(-3)));
        file.TermIds.ShouldBe([beach.Id]);
    }

    [Fact]
    public async Task carry_the_categories_of_each_files_active_terms_and_the_text_of_its_active_place_terms()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var item = await AddAsync(host, job, "Documents/Paris/beach.jpg", local: 10, remote: 10, hash: "hash", created: LongAgo, modified: LongAgo);
        var place = await AddCategoryAsync(host, "Place", Token);
        var document = await AddCategoryAsync(host, "Document", Token);
        var paris = await AddTermAsync(host, place.Id, "paris", Token);
        var london = await AddTermAsync(host, place.Id, "london", Token);
        var documents = await AddTermAsync(host, document.Id, "documents", Token);
        await LinkAsync(host, item, paris.Id, london.Id, documents.Id);
        Ok(await host.Services.GetRequiredService<ITermStore>().UpdateAsync(london with { Status = TermStatus.Ignored }, Token));

        var file = (await ListAsync(host, Criteria())).Entries.ShouldHaveSingleItem().File.ShouldBeOfType<Option<ListedImageFile>.Some>().Value;

        file.Categories.ShouldBe(["Document", "Place"]);
        file.Places.ShouldBe(["paris"]);
    }

    [Fact]
    public async Task list_a_file_that_is_only_at_the_provider_with_its_provider_size_and_time_and_no_local_hash()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        await AddAsync(host, job, "remote.jpg", remote: 20, modified: LongAgo);

        var file = (await ListAsync(host, Criteria())).Entries.ShouldHaveSingleItem().File.ShouldBeOfType<Option<ListedImageFile>.Some>().Value;

        (file.IsOnDisk, file.Size, file.LocalHash, file.ModifiedUtc).ShouldBe((false, 20L, Option.None<string>(), LongAgo));
    }

    [Fact]
    public async Task leave_files_stored_nowhere_out_of_a_full_listing()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        await AddAsync(host, job, "gone.jpg", local: ILocalObservationStore.DeletedSize);

        (await ListAsync(host, Criteria())).Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task list_only_the_files_added_after_the_cursor_and_report_the_highest_committed_change()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        await AddAsync(host, job, "old.jpg", local: 1);
        var cursor = await CursorAsync(host);
        var added = await AddAsync(host, job, "added.jpg", local: 1);

        var listing = await ChangesAsync(host, cursor);

        listing.Entries.ShouldHaveSingleItem().ItemId.ShouldBe(added);
        listing.ChangeCursor.ShouldBeGreaterThan(cursor);
        (await ChangesAsync(host, listing.ChangeCursor)).Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task list_a_file_whose_local_hash_or_path_changed_but_not_one_observed_again_unchanged()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var store = host.Services.GetRequiredService<ILocalObservationStore>();
        var stamp = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        Snapshot(await store.RecordAsync(job.Id, [Local("hashed.jpg", "first"), Local("same.jpg", "same")], [], stamp, Token));
        var moved = await AddAsync(host, job, "moved.jpg", local: 1);
        var cursor = await CursorAsync(host);

        Snapshot(await store.RecordAsync(job.Id, [Local("hashed.jpg", "second"), Local("same.jpg", "same")], [], stamp.AddSeconds(1), Token));
        await using (var context = await ContextAsync(host)) await context.Items.Where(row => row.Id == moved).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.LocalPath, new RelativePath("Pictures/moved.jpg")), Token);

        var listing = await ChangesAsync(host, cursor);

        listing.Entries.Select(entry => entry.File.ShouldBeOfType<Option<ListedImageFile>.Some>().Value.Path.Value).ShouldBe(["hashed.jpg", "Pictures/moved.jpg"], ignoreOrder: true);
    }

    [Fact]
    public async Task list_a_file_whose_term_links_were_added_or_removed_after_the_cursor()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var linked = await AddAsync(host, job, "linked.jpg", local: 1);
        var unlinked = await AddAsync(host, job, "unlinked.jpg", local: 1);
        await AddAsync(host, job, "untouched.jpg", local: 1);
        var term = await AddTermAsync(host, (await AddCategoryAsync(host, "Place", Token)).Id, "beach", Token);
        await LinkAsync(host, unlinked, term.Id);
        var cursor = await CursorAsync(host);

        await LinkAsync(host, linked, term.Id);
        await LinkAsync(host, unlinked);

        (await ChangesAsync(host, cursor)).Entries.Select(entry => entry.ItemId).ShouldBe([linked, unlinked], ignoreOrder: true);
    }

    [Fact]
    public async Task list_the_files_of_a_term_that_was_ignored_after_the_cursor()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var item = await AddAsync(host, job, "beach.jpg", local: 1);
        var term = await AddTermAsync(host, (await AddCategoryAsync(host, "Place", Token)).Id, "beach", Token);
        await LinkAsync(host, item, term.Id);
        var cursor = await CursorAsync(host);

        Ok(await host.Services.GetRequiredService<ITermStore>().UpdateAsync(term with { Status = TermStatus.Ignored }, Token));

        var file = (await ChangesAsync(host, cursor)).Entries.ShouldHaveSingleItem().File.ShouldBeOfType<Option<ListedImageFile>.Some>().Value;
        file.TermIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task list_items_deleted_after_the_cursor_as_removed_whichever_way_they_were_deleted()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var deleted = await AddAsync(host, job, "deleted.jpg", local: 1);
        var other = await OtherJobAsync(host);
        var withAccount = await AddAsync(host, other, "account.jpg", local: 1);
        var cursor = await CursorAsync(host);

        await using (var context = await ContextAsync(host)) await context.Items.Where(row => row.Id == deleted).ExecuteDeleteAsync(Token);
        (await host.Services.GetRequiredService<IAccountStore>().RemoveAsync(other.AccountId, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        var listing = await ChangesAsync(host, cursor);

        listing.Entries.Select(entry => entry.ItemId).ShouldBe([deleted, withAccount], ignoreOrder: true);
        listing.Entries.ShouldAllBe(entry => entry.File is Option<ListedImageFile>.None);
    }

    [Fact]
    public async Task leave_out_items_removed_before_the_cursor_and_every_removed_item_from_a_full_listing()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var deleted = await AddAsync(host, job, "deleted.jpg", local: 1);
        await using (var context = await ContextAsync(host)) await context.Items.Where(row => row.Id == deleted).ExecuteDeleteAsync(Token);

        (await ChangesAsync(host, await CursorAsync(host))).Entries.ShouldBeEmpty();
        (await ListAsync(host, Criteria())).Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task list_a_changed_file_now_stored_nowhere_as_removed()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var gone = await AddAsync(host, job, "gone.jpg", local: 5);
        var cursor = await CursorAsync(host);
        await using (var context = await ContextAsync(host)) await context.ItemSnapshots.Where(row => row.ItemId == gone).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Size, ILocalObservationStore.DeletedSize), Token);

        var entry = (await ChangesAsync(host, cursor)).Entries.ShouldHaveSingleItem();

        (entry.ItemId, entry.File).ShouldBe((gone, Option.None<ListedImageFile>()));
    }

    [Fact]
    public async Task page_files_and_removed_items_together_in_item_id_order()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var cursor = await CursorAsync(host);
        var ids = new List<ItemId>();
        for (var index = 0; index < 6; index++) ids.Add(await AddAsync(host, job, $"{index}.jpg", local: 1));
        var removed = ids.Where((_, index) => index % 2 == 0).ToList();
        await using (var context = await ContextAsync(host)) await context.Items.Where(row => removed.Contains(row.Id)).ExecuteDeleteAsync(Token);

        var entries = new List<ImageFileEntry>();
        var criteria = Criteria(take: 4) with { SinceChange = Option.Some(cursor) };
        ImageFileListing page;
        do
        {
            page = await ListAsync(host, criteria);
            entries.AddRange(page.Entries);
            criteria = criteria with { After = Option.Some(page.Entries[^1].ItemId) };
        }
        while (page.HasMore);

        entries.Select(entry => entry.ItemId).ShouldBe(ids.OrderBy(id => id.Value.ToString().ToUpperInvariant(), StringComparer.Ordinal));
        entries.Where(entry => entry.File is Option<ListedImageFile>.None).Select(entry => entry.ItemId).ShouldBe(removed, ignoreOrder: true);
    }

    [Fact]
    public async Task never_skip_a_change_committed_after_a_listing_that_ran_while_it_was_being_written()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var item = await AddAsync(host, job, "slow.jpg", local: 1, hash: "before");
        await using var writer = new SqliteConnection($"Data Source={host.DatabasePath};Pooling=False");
        await writer.OpenAsync(Token);
        await using var transaction = (SqliteTransaction)await writer.BeginTransactionAsync(Token);
        await using (var command = writer.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "UPDATE ItemSnapshots SET Hash = 'after' WHERE ItemId = $id AND SnapshotSource = 'Local'";
            command.Parameters.AddWithValue("$id", item.Value.ToString().ToUpperInvariant());
            (await command.ExecuteNonQueryAsync(Token)).ShouldBe(1);
        }

        var during = await ListAsync(host, Criteria());
        await transaction.CommitAsync(Token);
        var after = await ChangesAsync(host, during.ChangeCursor);

        during.Entries.ShouldHaveSingleItem().File.ShouldBeOfType<Option<ListedImageFile>.Some>().Value.LocalHash.ShouldBe(Option.Some("before"));
        after.Entries.ShouldHaveSingleItem().File.ShouldBeOfType<Option<ListedImageFile>.Some>().Value.LocalHash.ShouldBe(Option.Some("after"));
    }

    [Fact]
    public async Task ask_for_a_full_resync_for_a_cursor_below_the_pruned_removed_items_or_above_any_issued()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var old = await AddAsync(host, job, "old.jpg", local: 1);
        var early = await CursorAsync(host);
        await using (var context = await ContextAsync(host)) await context.Items.Where(row => row.Id == old).ExecuteDeleteAsync(Token);
        var afterRemoval = await CursorAsync(host);
        await AgeRemovedItemsAsync(host, old);

        await PruneAsync(host);

        (await ChangesAsync(host, early)).FullResyncRequired.ShouldBeTrue();
        (await ChangesAsync(host, early)).Entries.ShouldBeEmpty();
        (await ChangesAsync(host, afterRemoval)).FullResyncRequired.ShouldBeFalse();
        (await ChangesAsync(host, afterRemoval + 1_000)).FullResyncRequired.ShouldBeTrue();
        (await ListAsync(host, Criteria())).FullResyncRequired.ShouldBeFalse();
    }

    [Fact]
    public async Task prune_removed_items_remembered_longer_than_the_retention()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var old = await AddAsync(host, job, "old.jpg", local: 1);
        var recent = await AddAsync(host, job, "recent.jpg", local: 1);
        await using (var context = await ContextAsync(host)) await context.Items.ExecuteDeleteAsync(Token);
        await AgeRemovedItemsAsync(host, old);

        await PruneAsync(host);

        await using var check = await ContextAsync(host);
        (await check.RemovedItems.Select(row => row.ItemId).ToListAsync(Token)).ShouldBe([recent]);
    }

    private static ImageFileCriteria Criteria(int take = 100) => new(Option.None<ItemId>(), Option.None<long>(), Images, take);

    private static async Task<long> CursorAsync(PersistenceTestHost host) => (await ListAsync(host, Criteria(take: 1))).ChangeCursor;

    private static Task<ImageFileListing> ChangesAsync(PersistenceTestHost host, long cursor) => ListAsync(host, Criteria() with { SinceChange = Option.Some(cursor) });

    private static LocalSnapshot Local(string path, string hash) => new(new RelativePath(path), 1, DateTimeOffset.UnixEpoch, null, new ContentFingerprint(hash));

    private static void Snapshot(Result<Unit, StoreError> result) => result.ShouldBeOfType<Ok<Unit, StoreError>>();

    private static async Task AgeRemovedItemsAsync(PersistenceTestHost host, ItemId item)
    {
        await using var context = await ContextAsync(host);
        await context.RemovedItems.Where(row => row.ItemId == item).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.RemovedUtc, DateTimeOffset.UtcNow.AddDays(-IImageFileStore.RemovedItemRetentionDays - 1)), Token);
    }

    private static Task PruneAsync(PersistenceTestHost host) => host.Services.GetServices<IHostedService>().OfType<RemovedItemPruningService>().Single().PruneOnceAsync(Token);

    private static async Task<ImageFileListing> ListAsync(PersistenceTestHost host, ImageFileCriteria criteria)
        => (await host.Services.GetRequiredService<IImageFileStore>().ListAsync(criteria, Token)).ShouldBeOfType<Ok<ImageFileListing, StoreError>>().Value;

    private static Task<CloudSyncDbContext> ContextAsync(PersistenceTestHost host)
        => host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);

    private static async Task<SyncJob> JobAsync(PersistenceTestHost host) => await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);

    private static async Task<SyncJob> OtherJobAsync(PersistenceTestHost host)
    {
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "bob@example.com", "acct-2", DateTimeOffset.UnixEpoch);
        (await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var job = SyncJobStoreShould.NewJob(account.Id, BootstrapMode.Merge);
        (await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        return job;
    }

    private static async Task<ItemId> AddAsync(PersistenceTestHost host, SyncJob job, string path, long? local = null, long? remote = null, ItemType type = ItemType.File, string? hash = null, DateTimeOffset? created = null,
        DateTimeOffset? modified = null)
    {
        var id = new ItemId(Guid.NewGuid());
        await using var context = await ContextAsync(host);
        context.Items.Add(new ItemEntity
        {
            Id = id, SyncJobId = job.Id, ItemType = type, RemoteItemId = new RemoteItemId(id.Value.ToString()), LocalPath = new RelativePath(path), IsOnDisk = local >= 0, CreatedUtc = created ?? LongAgo, UpdatedUtc = LongAgo
        });
        foreach (var (size, source) in new[] { (local, SnapshotSource.Local), (remote, SnapshotSource.Remote) })
        {
            if (size is { } bytes)
            {
                context.ItemSnapshots.Add(new ItemSnapshotEntity
                {
                    Id = new SnapshotId(Guid.NewGuid()), ItemId = id, Size = bytes, SnapshotSource = source, Hash = source == SnapshotSource.Local ? hash : "remote-hash", ModifiedUtc = modified ?? LongAgo, ObservedUtc = LongAgo
                });
            }
        }

        await context.SaveChangesAsync(Token);

        return id;
    }

    private static async Task LinkAsync(PersistenceTestHost host, ItemId item, params TermId[] terms)
        => Ok(await host.Services.GetRequiredService<IFileClassificationStore>().ReplaceAutoLinksAsync([new ItemTermLinks(item, terms)], Token));
}
