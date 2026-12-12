using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static AStarDev.CloudSync.Persistence.TestsUnit.ClassificationTestData;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class DuplicateStoreShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GroupIdenticalFilesInOneAccount()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        await AddAsync(host, job, "a/photo.jpg", 100, "same");
        await AddAsync(host, job, "b/photo.jpg", 100, "same");
        await AddAsync(host, job, "c/copy.jpg", 100, "same");
        await AddAsync(host, job, "other.jpg", 100, "different");

        var page = await GroupsAsync(host);

        var group = page.Groups.ShouldHaveSingleItem();
        (group.Key.AccountId, group.Key.Size, group.Key.Hash, group.WastedBytes).ShouldBe((job.AccountId, 100L, "same", 200L));
        group.AccountName.ShouldNotBeNullOrEmpty();
        group.Copies.Total.ShouldBe(3);
        group.Copies.Items.Select(copy => copy.Path.Value).ShouldBe(["a/photo.jpg", "b/photo.jpg", "c/copy.jpg"]);
        group.Copies.Items.ShouldAllBe(copy => copy.LocalRootPath == job.LocalRootPath);
        (page.Total, page.WastedBytes).ShouldBe((1, 200L));
    }

    [Fact]
    public async Task NotGroupFilesInDifferentAccounts()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var other = await ItemStateStoreShould.AddOtherJobAsync(host);
        await AddAsync(host, job, "photo.jpg", 100, "same");
        await AddAsync(host, other, "photo.jpg", 100, "same");

        var page = await GroupsAsync(host);

        page.Groups.ShouldBeEmpty();
        page.Total.ShouldBe(0);
    }

    [Fact]
    public async Task ExcludeEmptyAndUnhashedFiles()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        await AddAsync(host, job, "empty-1", 0, "empty");
        await AddAsync(host, job, "empty-2", 0, "empty");
        await AddAsync(host, job, "unhashed-1", 100, null);
        await AddAsync(host, job, "unhashed-2", 100, null);
        await AddAsync(host, job, "gone-1", ILocalObservationStore.DeletedSize, "gone", onDisk: false);
        await AddAsync(host, job, "gone-2", ILocalObservationStore.DeletedSize, "gone", onDisk: false);

        (await GroupsAsync(host)).Groups.ShouldBeEmpty();
    }

    [Fact]
    public async Task CountUnhashedFiles()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        await AddAsync(host, job, "unhashed-1", 100, null);
        await AddAsync(host, job, "unhashed-2", 50, null);
        await AddAsync(host, job, "hashed", 100, "hash");
        await AddAsync(host, job, "empty", 0, null);
        await AddAsync(host, job, "gone", ILocalObservationStore.DeletedSize, null, onDisk: false);

        (await GroupsAsync(host)).UnhashedFiles.ShouldBe(2);
    }

    [Fact]
    public async Task TreatOnePathUnderTwoJobsAsOneFile()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var second = await AddJobAsync(host, job with { Id = new SyncJobId(Guid.NewGuid()), LocalRootPath = job.LocalRootPath + "/" });
        var nested = await AddJobAsync(host, job with { Id = new SyncJobId(Guid.NewGuid()), LocalRootPath = job.LocalRootPath + "/sub" });
        await AddAsync(host, job, "sub/photo.jpg", 100, "same");
        await AddAsync(host, second, "sub/photo.jpg", 100, "same");
        await AddAsync(host, nested, "photo.jpg", 100, "same");

        var page = await GroupsAsync(host);

        page.Groups.ShouldBeEmpty();
    }

    [Fact]
    public async Task OrderGroupsByWastedSpace()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        foreach (var (hash, size, copies) in new[] { ("small", 10L, 2), ("many", 30L, 4), ("large", 50L, 2) })
            for (var copy = 0; copy < copies; copy++) await AddAsync(host, job, $"{hash}-{copy}", size, hash);

        var page = await GroupsAsync(host);

        page.Groups.Select(group => (group.Key.Hash, group.WastedBytes)).ShouldBe([("many", 90L), ("large", 50L), ("small", 10L)]);
        page.WastedBytes.ShouldBe(150);
    }

    [Fact]
    public async Task PageGroupsAndCopies()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        for (var group = 1; group <= 3; group++)
            for (var copy = 0; copy < 3; copy++) await AddAsync(host, job, $"g{group}/c{copy}", group * 10L, $"hash-{group}");
        var store = host.Services.GetRequiredService<IDuplicateStore>();

        var first = await GroupsAsync(host, skip: 0, take: 2, copyTake: 2);
        var second = await GroupsAsync(host, skip: 2, take: 2, copyTake: 2);
        var key = first.Groups[0].Key;
        var rest = (await store.ListCopiesAsync(key, 2, 2, Token)).ShouldBeOfType<Ok<Page<DuplicateCopy>, StoreError>>().Value;

        first.Total.ShouldBe(3);
        first.Groups.Concat(second.Groups).Select(group => group.Key.Hash).ShouldBe(["hash-3", "hash-2", "hash-1"]);
        first.Groups.ShouldAllBe(group => group.Copies.Total == 3 && group.Copies.Items.Count == 2);
        first.Groups[0].Copies.Items.Concat(rest.Items).Select(copy => copy.Path.Value).ShouldBe(["g3/c0", "g3/c1", "g3/c2"]);
        rest.Total.ShouldBe(3);
    }

    [Fact]
    public async Task UseTheSizeHashIndex()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await using var command = DuplicateStore.Groups(context).CreateDbCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
        await context.Database.OpenConnectionAsync(Token);

        var plan = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(Token))
            while (await reader.ReadAsync(Token)) plan.Add(reader.GetString(3));

        plan.ShouldContain(detail => detail.Contains("INDEX IX_ItemSnapshots_Size_Hash"));
        plan.ShouldNotContain(detail => detail.StartsWith("SCAN") && detail.Contains("ItemSnapshots") && !detail.Contains("INDEX"));
    }

    [Fact]
    public async Task FilterGroupsByName()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        await AddAsync(host, job, "holiday/Beach.jpg", 100, "beach");
        await AddAsync(host, job, "copy/beach.jpg", 100, "beach");
        await AddAsync(host, job, "beach/report-1.pdf", 50, "report");
        await AddAsync(host, job, "beach/report-2.pdf", 50, "report");

        var page = await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, Name: "BEACH"));

        page.Groups.ShouldHaveSingleItem().Key.Hash.ShouldBe("beach");
        (page.Total, page.WastedBytes).ShouldBe((1, 100L));
    }

    [Fact]
    public async Task FilterGroupsByEveryWordOfTheNameIgnoringAccentsAndInFoldersOnlyWhenAsked()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        await AddAsync(host, job, "a/Málaga beach.jpg", 100, "beach");
        await AddAsync(host, job, "b/copy.jpg", 100, "beach");
        await AddAsync(host, job, "Spain/IMG_1.jpg", 50, "spain");
        await AddAsync(host, job, "c/IMG_1.jpg", 50, "spain");

        (await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, Name: "beach malaga"))).Groups.Select(group => group.Key.Hash).ShouldBe(["beach"]);
        (await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, Name: "spain img"))).Groups.ShouldBeEmpty();
        (await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, Name: "spain img", IncludeFolders: true))).Groups.Select(group => group.Key.Hash).ShouldBe(["spain"]);
    }

    [Fact]
    public async Task FilterGroupsByMinimumSize()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        foreach (var (hash, size) in new[] { ("small", 99L), ("edge", 100L), ("large", 200L) })
            for (var copy = 0; copy < 2; copy++) await AddAsync(host, job, $"{hash}-{copy}", size, hash);

        var page = await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, MinimumSize: 100));

        page.Groups.Select(group => group.Key.Hash).ShouldBe(["large", "edge"]);
        page.Total.ShouldBe(2);
    }

    [Fact]
    public async Task FilterGroupsBySmallerThan()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        foreach (var (hash, size) in new[] { ("small", 99L), ("edge", 100L), ("large", 200L) })
            for (var copy = 0; copy < 2; copy++) await AddAsync(host, job, $"{hash}-{copy}", size, hash);

        var page = await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, SmallerThan: 100));

        page.Groups.Select(group => group.Key.Hash).ShouldBe(["small"]);
        (page.Total, page.WastedBytes).ShouldBe((1, 99L));
    }

    [Fact]
    public async Task FilterGroupsByActiveTermTextIgnoringCase()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var place = await AddCategoryAsync(host, "Place", Token);
        var paris = await AddTermAsync(host, place.Id, "Paris", Token);
        var rome = await AddTermAsync(host, place.Id, "Rome", Token);
        var classification = host.Services.GetRequiredService<IFileClassificationStore>();
        foreach (var (hash, term) in new[] { ("paris", paris), ("rome", rome) })
        {
            await classification.AssignUserLinkAsync(await AddAsync(host, job, hash + "-1", 100, hash), term.Id, Token);
            await AddAsync(host, job, hash + "-2", 100, hash);
        }

        await AddAsync(host, job, "plain-1", 10, "plain");
        await AddAsync(host, job, "plain-2", 10, "plain");

        (await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, Term: "PÁRIS"))).Groups.Select(group => group.Key.Hash).ShouldBe(["paris"]);
        (await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, Term: "ARI"))).Groups.ShouldBeEmpty();
        (await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, Term: "ARI", TermInsideWords: true))).Groups.Select(group => group.Key.Hash).ShouldBe(["paris"]);
        (await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, Term: "nowhere"))).Groups.ShouldBeEmpty();
    }

    [Fact]
    public async Task FilterGroupsByAnyChosenTermOfACategoryAndEveryCategory()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var colour = await AddCategoryAsync(host, "Colour", Token);
        var place = await AddCategoryAsync(host, "Place", Token);
        var red = await AddTermAsync(host, colour.Id, "red", Token);
        var blue = await AddTermAsync(host, colour.Id, "blue", Token);
        var paris = await AddTermAsync(host, place.Id, "paris", Token);
        var classification = host.Services.GetRequiredService<IFileClassificationStore>();
        foreach (var (hash, terms) in new[] { ("red-paris", new[] { red, paris }), ("blue-paris", [blue, paris]), ("red", [red]), ("paris", [paris]) })
        {
            var item = await AddAsync(host, job, hash + "-1", 100, hash);
            foreach (var term in terms) await classification.AssignUserLinkAsync(item, term.Id, Token);
            await AddAsync(host, job, hash + "-2", 100, hash);
        }

        await AddAsync(host, job, "plain-1", 10, "plain");
        await AddAsync(host, job, "plain-2", 10, "plain");

        (await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, TermIds: [red.Id, blue.Id, paris.Id]))).Groups.Select(group => group.Key.Hash).Order().ShouldBe(["blue-paris", "red-paris"]);
        (await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, TermIds: [red.Id]))).Groups.Select(group => group.Key.Hash).Order().ShouldBe(["red", "red-paris"]);
        (await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, TermIds: [new TermId(Guid.NewGuid())]))).Groups.ShouldBeEmpty();
    }

    [Fact]
    public async Task KeepWholeGroupWhenOneCopyMatches()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        await AddAsync(host, job, "a/holiday.jpg", 100, "same");
        await AddAsync(host, job, "b/IMG_001.jpg", 100, "same");
        await AddAsync(host, job, "c/IMG_002.jpg", 100, "same");

        var page = await GroupsAsync(host, criteria: new DuplicateCriteria(0, 50, 50, Name: "holiday"));

        var group = page.Groups.ShouldHaveSingleItem();
        group.Copies.Total.ShouldBe(3);
        group.Copies.Items.Select(copy => copy.Path.Value).ShouldBe(["a/holiday.jpg", "b/IMG_001.jpg", "c/IMG_002.jpg"]);
        page.WastedBytes.ShouldBe(200);
    }

    private static async Task<DuplicateGroupsPage> GroupsAsync(PersistenceTestHost host, int skip = 0, int take = 50, int copyTake = 50, DuplicateCriteria? criteria = null)
        => (await host.Services.GetRequiredService<IDuplicateStore>().ListGroupsAsync(criteria ?? new DuplicateCriteria(skip, take, copyTake), Token))
            .ShouldBeOfType<Ok<DuplicateGroupsPage, StoreError>>().Value;

    private static async Task<SyncJob> AddJobAsync(PersistenceTestHost host, SyncJob job)
    {
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        context.SyncJobs.Add(SyncJobEntity.From(job));
        await context.SaveChangesAsync(Token);

        return job;
    }

    private static async Task<ItemId> AddAsync(PersistenceTestHost host, SyncJob job, string path, long size, string? hash, bool onDisk = true)
    {
        var id = new ItemId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        context.Items.Add(new ItemEntity { Id = id, SyncJobId = job.Id, ItemType = ItemType.File, RemoteItemId = new RemoteItemId(id.Value.ToString()), LocalPath = new RelativePath(path), IsOnDisk = onDisk, CreatedUtc = now, UpdatedUtc = now });
        context.ItemSnapshots.Add(new ItemSnapshotEntity { Id = new SnapshotId(Guid.NewGuid()), ItemId = id, Size = size, Hash = hash, SnapshotSource = SnapshotSource.Local, ModifiedUtc = now, ObservedUtc = now });
        context.ItemSnapshots.Add(new ItemSnapshotEntity { Id = new SnapshotId(Guid.NewGuid()), ItemId = id, Size = size, Hash = "remote-" + hash, SnapshotSource = SnapshotSource.Remote, ModifiedUtc = now, ObservedUtc = now });
        await context.SaveChangesAsync(Token);

        return id;
    }
}
