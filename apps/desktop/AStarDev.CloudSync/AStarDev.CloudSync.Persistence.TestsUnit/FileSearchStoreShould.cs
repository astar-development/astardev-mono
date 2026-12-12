using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using static AStarDev.CloudSync.Persistence.TestsUnit.ClassificationTestData;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class FileSearchStoreShould
{
    private const string PreviousMigration = "20261202190344_AddSyncScopeExclusions";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task return_files_only_with_their_account_size_and_path()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        await AddAsync(host, job, "Docs", local: 1, type: ItemType.Folder);
        await AddAsync(host, job, "Docs/a.txt", local: 7);

        var found = (await SearchAsync(host)).Files.ShouldHaveSingleItem();

        found.Path.Value.ShouldBe("Docs/a.txt");
        found.Size.ShouldBe(7);
        found.IsOnDisk.ShouldBeTrue();
        found.LocalRootPath.ShouldBe(job.LocalRootPath);
        found.AccountName.ShouldNotBeNullOrEmpty();
        found.Categories.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("REPORT", "Docs/Annual Report.pdf")]
    [InlineData("été", "ÉTÉ.jpg")]
    [InlineData("100%", "100% done.txt")]
    [InlineData("a_b", "a_b.txt")]
    public async Task match_the_file_name_ignoring_case_and_taking_every_character_literally(string name, string expected)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        foreach (var path in new[] { "Docs/Annual Report.pdf", "report folder/other.txt", "ÉTÉ.jpg", "100% done.txt", "1000 done.txt", "a_b.txt", "axb.txt" })
            await AddAsync(host, job, path, local: 1);

        var page = await SearchAsync(host, name: name);

        Paths(page).ShouldBe([expected]);
        page.Total.ShouldBe(1);
    }

    [Fact]
    public async Task match_every_word_of_the_name_in_any_order_ignoring_accents_and_in_folders_only_when_asked()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        foreach (var path in new[] { "Holidays/beach Spain.jpg", "beach.jpg", "2019 Spain/IMG_1.jpg", "Málaga/IMG_2.jpg", "Malaga sunset.jpg" })
            await AddAsync(host, job, path, local: 1);

        Paths(await SearchAsync(host, name: "spain beach")).ShouldBe(["Holidays/beach Spain.jpg"]);
        Paths(await SearchAsync(host, name: "spain")).ShouldBe(["Holidays/beach Spain.jpg"]);
        Paths(await SearchAsync(host, criteria => criteria with { Name = "spain img" , IncludeFolders = true })).ShouldBe(["2019 Spain/IMG_1.jpg"]);
        Paths(await SearchAsync(host, name: "MALAGA")).ShouldBe(["Malaga sunset.jpg"]);
        Paths(await SearchAsync(host, criteria => criteria with { Name = "málaga", IncludeFolders = true })).ShouldBe(["Málaga/IMG_2.jpg", "Malaga sunset.jpg"], ignoreOrder: true);
    }

    [Theory]
    [InlineData(10L, null, new[] { "c", "d" })]
    [InlineData(null, 20L, new[] { "a", "b" })]
    [InlineData(5L, 30L, new[] { "b", "c" })]
    [InlineData(10L, 20L, new string[0])]
    public async Task bound_the_size_strictly(long? larger, long? smaller, string[] expected)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        foreach (var (path, size) in new[] { ("a", 5L), ("b", 10L), ("c", 20L), ("d", 30L) })
            await AddAsync(host, job, path, local: size);

        var page = await SearchAsync(host, larger: larger, smaller: smaller);

        Paths(page).ShouldBe(expected);
    }

    [Fact]
    public async Task use_the_local_size_on_disk_otherwise_the_remote_one_and_leave_out_files_stored_nowhere()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        await AddAsync(host, job, "both", local: 5, remote: 50);
        await AddAsync(host, job, "deleted", local: ILocalObservationStore.DeletedSize, remote: 60);
        await AddAsync(host, job, "online", remote: 70);
        await AddAsync(host, job, "gone", local: ILocalObservationStore.DeletedSize);

        var page = await SearchAsync(host, sort: FileSearchSort.Size);

        page.Files.Select(file => (file.Path.Value, file.Size, file.IsOnDisk)).ShouldBe([("both", 5L, true), ("deleted", 60L, false), ("online", 70L, false)]);
    }

    [Fact]
    public async Task count_per_term_only_the_files_search_can_return()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var place = await AddCategoryAsync(host, "Place", Token);
        var beach = await AddTermAsync(host, place.Id, "beach", Token);
        var lake = await AddTermAsync(host, place.Id, "lake", Token);
        await LinkAsync(host, await AddAsync(host, job, "online", remote: 70), beach.Id);
        await LinkAsync(host, await AddAsync(host, job, "local", local: 5), beach.Id, lake.Id);
        await LinkAsync(host, await AddAsync(host, job, "gone", local: ILocalObservationStore.DeletedSize), beach.Id, lake.Id);
        await LinkAsync(host, await AddAsync(host, job, "nowhere"), lake.Id);

        var counts = (await host.Services.GetRequiredService<IFileSearchStore>().CountFilesByTermAsync(Token)).ShouldBeOfType<Ok<IReadOnlyDictionary<TermId, int>, StoreError>>().Value;

        counts.ShouldBe(new Dictionary<TermId, int> { [beach.Id] = 2, [lake.Id] = 1 }, ignoreOrder: true);
        (await SearchAsync(host, terms: [beach.Id])).Total.ShouldBe(counts[beach.Id]);
        (await SearchAsync(host, terms: [lake.Id])).Total.ShouldBe(counts[lake.Id]);
    }

    [Fact]
    public async Task match_any_chosen_term_of_a_category_and_every_category_through_active_terms_only()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var colour = await AddCategoryAsync(host, "Colour", Token);
        var place = await AddCategoryAsync(host, "Place", Token);
        var red = await AddTermAsync(host, colour.Id, "red", Token);
        var blue = await AddTermAsync(host, colour.Id, "blue", Token);
        var york = await AddTermAsync(host, place.Id, "york", Token);
        var paris = await AddTermAsync(host, place.Id, "paris", Token);
        await LinkAsync(host, await AddAsync(host, job, "a", local: 1), red.Id, york.Id);
        await LinkAsync(host, await AddAsync(host, job, "b", local: 1), blue.Id, paris.Id);
        await LinkAsync(host, await AddAsync(host, job, "c", local: 1), blue.Id, york.Id);
        await LinkAsync(host, await AddAsync(host, job, "d", local: 1), york.Id);
        await AddAsync(host, job, "e", local: 1);

        var page = await SearchAsync(host, terms: [red.Id, blue.Id, york.Id]);

        Paths(page).ShouldBe(["a", "c"]);
        page.Files[0].Categories.ShouldBe(["Colour", "Place"]);
        Paths(await SearchAsync(host, terms: [red.Id, blue.Id])).ShouldBe(["a", "b", "c"]);

        await UpdateAsync(host, blue with { Status = TermStatus.Ignored });

        Paths(await SearchAsync(host, terms: [red.Id, blue.Id, york.Id])).ShouldBe(["a"]);
    }

    [Fact]
    public async Task match_the_text_of_an_active_term_ignoring_case()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var weather = await AddCategoryAsync(host, "Weather", Token);
        var storm = await AddTermAsync(host, weather.Id, "Storm", Token);
        var été = await AddTermAsync(host, weather.Id, "été", Token);
        var rain = await AddTermAsync(host, weather.Id, "rain", Token);
        await LinkAsync(host, await AddAsync(host, job, "a", local: 1), storm.Id);
        await LinkAsync(host, await AddAsync(host, job, "b", local: 1), été.Id);
        await LinkAsync(host, await AddAsync(host, job, "c", local: 1), rain.Id);
        await AddAsync(host, job, "storm.txt", local: 1);

        Paths(await SearchAsync(host, term: "STORM")).ShouldBe(["a"]);
        Paths(await SearchAsync(host, term: "STOR")).ShouldBeEmpty();
        Paths(await SearchAsync(host, criteria => criteria with { Term = "STOR", TermInsideWords = true })).ShouldBe(["a"]);
        Paths(await SearchAsync(host, term: "ete")).ShouldBe(["b"]);
        Paths(await SearchAsync(host, term: "ÉTÉ")).ShouldBe(["b"]);

        await UpdateAsync(host, storm with { Status = TermStatus.Ignored });

        Paths(await SearchAsync(host, term: "storm")).ShouldBeEmpty();
    }

    [Fact]
    public async Task combine_every_filter_with_and()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var colour = await AddCategoryAsync(host, "Colour", Token);
        var red = await AddTermAsync(host, colour.Id, "red", Token);
        await LinkAsync(host, await AddAsync(host, job, "match.txt", local: 15), red.Id);
        await LinkAsync(host, await AddAsync(host, job, "match-small.txt", local: 1), red.Id);
        await LinkAsync(host, await AddAsync(host, job, "match-big.txt", local: 99), red.Id);
        await LinkAsync(host, await AddAsync(host, job, "other.txt", local: 15), red.Id);
        await AddAsync(host, job, "match-uncategorised.txt", local: 15);
        await LinkAsync(host, await AddAsync(host, job, "match-blue.txt", local: 15), (await AddTermAsync(host, colour.Id, "blue", Token)).Id);

        var page = await SearchAsync(host, name: "match", larger: 10, smaller: 20, terms: [red.Id], term: "red");

        Paths(page).ShouldBe(["match.txt"]);
    }

    [Fact]
    public async Task filter_by_account()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var first = await JobAsync(host);
        var second = await SecondAccountJobAsync(host);
        await AddAsync(host, first, "mine.jpg", local: 1);
        await AddAsync(host, second, "theirs.jpg", local: 1);

        Paths(await SearchAsync(host, criteria => criteria with { Account = Option.Some(second.AccountId) })).ShouldBe(["theirs.jpg"]);
        Paths(await SearchAsync(host, criteria => criteria with { Account = Option.Some(new AccountId(Guid.NewGuid())) })).ShouldBeEmpty();
    }

    [Fact]
    public async Task filter_by_the_modified_time_from_on_or_after_to_before_using_the_local_time_when_stored_locally()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var day = new DateTimeOffset(2024, 6, 1, 0, 0, 0, TimeSpan.Zero);
        await AddAsync(host, job, "start", local: 1, modified: day);
        await AddAsync(host, job, "end", local: 1, modified: day.AddDays(1));
        await AddAsync(host, job, "before", local: 1, modified: day.AddTicks(-1));
        await AddAsync(host, job, "local-wins", local: 1, remote: 1, modified: day.AddHours(1), remoteModified: day.AddYears(-1));
        await AddAsync(host, job, "online", remote: 1, modified: day.AddHours(2));

        var page = await SearchAsync(host, criteria => criteria with { ModifiedFrom = Option.Some(day), ModifiedBefore = Option.Some(day.AddDays(1)) });

        Paths(page).ShouldBe(["local-wins", "online", "start"]);
        Paths(await SearchAsync(host, criteria => criteria with { ModifiedFrom = Option.Some(day.AddDays(1)) })).ShouldBe(["end"]);
        Paths(await SearchAsync(host, criteria => criteria with { ModifiedBefore = Option.Some(day) })).ShouldBe(["before"]);
    }

    [Fact]
    public async Task filter_by_extension_ignoring_case()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        foreach (var path in new[] { "Pictures/a.JPG", "b.heic", "c.jpg.txt", "jpg", "Docs.jpg/readme", "d.png" })
            await AddAsync(host, job, path, local: 1);

        var page = await SearchAsync(host, criteria => criteria with { Extensions = ["jpg", "heic"] });

        Paths(page).ShouldBe(["Pictures/a.JPG", "b.heic"]);
    }

    [Fact]
    public async Task combine_the_account_modified_time_and_extension_filters_with_the_others()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var other = await SecondAccountJobAsync(host);
        var day = new DateTimeOffset(2024, 6, 1, 0, 0, 0, TimeSpan.Zero);
        await AddAsync(host, job, "beach.jpg", local: 1, modified: day);
        await AddAsync(host, job, "beach.txt", local: 1, modified: day);
        await AddAsync(host, job, "beach-old.jpg", local: 1, modified: day.AddYears(-1));
        await AddAsync(host, other, "beach-other.jpg", local: 1, modified: day);

        var page = await SearchAsync(host, criteria => criteria with { Name = "beach", Account = Option.Some(job.AccountId), ModifiedFrom = Option.Some(day), Extensions = ["jpg"] });

        Paths(page).ShouldBe(["beach.jpg"]);
    }

    [Fact]
    public async Task follow_changes_to_the_modified_time()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var day = new DateTimeOffset(2024, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var item = await AddAsync(host, job, "a", local: 1, modified: day.AddYears(-1));
        await using (var context = await ContextAsync(host))
        {
            (await context.ItemSnapshots.SingleAsync(row => row.ItemId == item, Token)).ModifiedUtc = day;
            await context.SaveChangesAsync(Token);
        }

        Paths(await SearchAsync(host, criteria => criteria with { ModifiedFrom = Option.Some(day) })).ShouldBe(["a"]);
    }

    [Theory]
    [InlineData(FileSearchSort.Name, false, new[] { "z/Apple", "a/banana", "m/Cherry", "date" })]
    [InlineData(FileSearchSort.Name, true, new[] { "date", "m/Cherry", "a/banana", "z/Apple" })]
    [InlineData(FileSearchSort.Size, false, new[] { "date", "m/Cherry", "a/banana", "z/Apple" })]
    [InlineData(FileSearchSort.Size, true, new[] { "z/Apple", "a/banana", "m/Cherry", "date" })]
    [InlineData(FileSearchSort.Category, false, new[] { "m/Cherry", "a/banana", "z/Apple", "date" })]
    [InlineData(FileSearchSort.Category, true, new[] { "a/banana", "m/Cherry", "date", "z/Apple" })]
    public async Task order_across_pages(FileSearchSort sort, bool descending, string[] expected)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var animal = await AddCategoryAsync(host, "Animal", Token);
        var zoo = await AddCategoryAsync(host, "zoo", Token);
        var cat = await AddTermAsync(host, animal.Id, "cat", Token);
        var cage = await AddTermAsync(host, zoo.Id, "cage", Token);
        await AddAsync(host, job, "z/Apple", local: 40);
        await LinkAsync(host, await AddAsync(host, job, "a/banana", local: 30), cage.Id);
        await LinkAsync(host, await AddAsync(host, job, "m/Cherry", local: 20), cage.Id, cat.Id);
        await AddAsync(host, job, "date", local: 10);

        var first = await SearchAsync(host, sort: sort, descending: descending, take: 2);
        var second = await SearchAsync(host, sort: sort, descending: descending, skip: 2, take: 2);

        Paths(first).Concat(Paths(second)).ShouldBe(expected);
        second.Total.ShouldBe(4);
    }

    [Fact]
    public async Task pick_the_first_term_alphabetically_leaving_out_the_files_own_extension()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var photo = await AddCategoryAsync(host, "Photo", Token);
        var jpg = await AddTermAsync(host, photo.Id, "jpg", Token);
        var zebra = await AddTermAsync(host, photo.Id, "zebra", Token);
        var lake = await AddTermAsync(host, photo.Id, "Lake", Token);
        await LinkAsync(host, await AddAsync(host, job, "a.JPG", local: 1), jpg.Id, zebra.Id, lake.Id);
        await LinkAsync(host, await AddAsync(host, job, "b.jpg", local: 1), jpg.Id);
        await AddAsync(host, job, "c.jpg", local: 1);

        var page = await SearchAsync(host);

        page.Files.Select(file => file.Term.ToNullable()).ShouldBe(["Lake", null, null]);
    }

    [Fact]
    public async Task follow_changes_to_snapshots_paths_links_categories_and_items()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var colour = await AddCategoryAsync(host, "Colour", Token);
        var other = await AddCategoryAsync(host, "Other", Token);
        var red = await AddTermAsync(host, colour.Id, "red", Token);
        var item = await AddAsync(host, job, "old", local: 1);
        await LinkAsync(host, item, red.Id);
        await using (var context = await ContextAsync(host))
        {
            (await context.Items.SingleAsync(row => row.Id == item, Token)).LocalPath = new RelativePath("folder/new");
            (await context.ItemSnapshots.SingleAsync(row => row.ItemId == item, Token)).Size = 9;
            await context.SaveChangesAsync(Token);
        }

        await UpdateAsync(host, red with { CategoryId = other.Id });
        await host.Services.GetRequiredService<ICategoryStore>().RenameAsync(other.Id, "Renamed", Token);

        var found = (await SearchAsync(host, name: "new")).Files.ShouldHaveSingleItem();
        (await SearchAsync(host, criteria => criteria with { Name = "folder", IncludeFolders = true })).Total.ShouldBe(1);
        found.Size.ShouldBe(9);
        found.Categories.ShouldBe(["Renamed"]);

        await host.Services.GetRequiredService<ITermStore>().RemoveAsync(red.Id, Token);
        (await SearchAsync(host, terms: [red.Id])).Total.ShouldBe(0);

        await using (var context = await ContextAsync(host))
            await context.Items.Where(row => row.Id == item).ExecuteDeleteAsync(Token);

        (await SearchAsync(host)).Total.ShouldBe(0);
    }

    [Fact]
    public async Task find_files_stored_before_the_search_index_existed()
    {
        await using var host = PersistenceTestHost.Create();
        Directory.CreateDirectory(Path.GetDirectoryName(host.DatabasePath)!);
        await using (var context = await ContextAsync(host))
            await context.GetService<IMigrator>().MigrateAsync(PreviousMigration, Token);
        var stored = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var job = stored.Id.Value.ToString().ToUpperInvariant();
        var item = Guid.NewGuid().ToString().ToUpperInvariant();
        var category = Guid.NewGuid().ToString().ToUpperInvariant();
        var term = Guid.NewGuid().ToString().ToUpperInvariant();
        await using (var context = await ContextAsync(host))
        {
            await context.Database.ExecuteSqlAsync($"INSERT INTO Items (Id, SyncJobId, ItemType, RemoteItemId, LocalPath, CreatedUtc, UpdatedUtc, IsOnDisk) VALUES ({item}, {job}, 'File', 'r', 'a/b/old.txt', 0, 0, 0)", Token);
            await context.Database.ExecuteSqlAsync($"INSERT INTO ItemSnapshots (Id, ItemId, Size, ModifiedUtc, ObservedUtc, SnapshotSource) VALUES ({Guid.NewGuid().ToString().ToUpperInvariant()}, {item}, 12, 0, 0, 'Remote')", Token);
            await context.Database.ExecuteSqlAsync($"INSERT INTO Categories (Id, Name) VALUES ({category}, 'Colour')", Token);
            await context.Database.ExecuteSqlAsync($"INSERT INTO Terms (Id, Text, CategoryId, Source, Status) VALUES ({term}, 'red', {category}, 'Seed', 'Active')", Token);
            await context.Database.ExecuteSqlAsync($"INSERT INTO FileLinks (ItemId, TermId, Origin) VALUES ({item}, {term}, 'Auto')", Token);
        }

        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);

        var found = (await SearchAsync(host, name: "old")).Files.ShouldHaveSingleItem();
        found.Size.ShouldBe(12);
        found.Categories.ShouldBe(["Colour"]);
        (await SearchAsync(host, criteria => criteria with { Account = Option.Some(stored.AccountId), Extensions = ["txt"], ModifiedBefore = Option.Some(new DateTimeOffset(1, 1, 2, 0, 0, 0, TimeSpan.Zero)) })).Total.ShouldBe(1);
        (await SearchAsync(host, criteria => criteria with { Name = "b a", IncludeFolders = true })).Total.ShouldBe(1);
    }

    private static IEnumerable<string> Paths(FileSearchPage page) => page.Files.Select(file => file.Path.Value);

    private static async Task<FileSearchPage> SearchAsync(PersistenceTestHost host, Func<FileSearchCriteria, FileSearchCriteria> change)
        => (await host.Services.GetRequiredService<IFileSearchStore>().SearchAsync(change(new FileSearchCriteria("", null, null, [], FileSearchSort.Name, false, 0, 100)), Token))
            .ShouldBeOfType<Ok<FileSearchPage, StoreError>>().Value;

    private static async Task<SyncJob> SecondAccountJobAsync(PersistenceTestHost host)
    {
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "bob@example.com", "acct-2", DateTimeOffset.UnixEpoch);
        Stored(await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token));
        var job = SyncJobStoreShould.NewJob(account.Id, BootstrapMode.Merge);
        Stored(await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token));

        return job;
    }

    private static void Stored(Result<Unit, StoreError> result) => result.ShouldBeOfType<Ok<Unit, StoreError>>();

    private static async Task<FileSearchPage> SearchAsync(PersistenceTestHost host, string name = "", long? larger = null, long? smaller = null, IReadOnlyList<TermId>? terms = null, FileSearchSort sort = FileSearchSort.Name, bool descending = false, int skip = 0, int take = 100, string term = "")
        => (await host.Services.GetRequiredService<IFileSearchStore>().SearchAsync(new FileSearchCriteria(name, larger, smaller, terms ?? [], sort, descending, skip, take, term), Token))
            .ShouldBeOfType<Ok<FileSearchPage, StoreError>>().Value;

    private static Task<CloudSyncDbContext> ContextAsync(PersistenceTestHost host)
        => host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);

    private static async Task<SyncJob> JobAsync(PersistenceTestHost host) => await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);

    private static async Task<ItemId> AddAsync(PersistenceTestHost host, SyncJob job, string path, long? local = null, long? remote = null, ItemType type = ItemType.File, DateTimeOffset? modified = null, DateTimeOffset? remoteModified = null)
    {
        var id = new ItemId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        await using var context = await ContextAsync(host);
        context.Items.Add(new ItemEntity { Id = id, SyncJobId = job.Id, ItemType = type, RemoteItemId = new RemoteItemId(id.Value.ToString()), LocalPath = new RelativePath(path), IsOnDisk = local >= 0, CreatedUtc = now, UpdatedUtc = now });
        foreach (var (size, source) in new[] { (local, SnapshotSource.Local), (remote, SnapshotSource.Remote) })
            if (size is { } bytes)
                context.ItemSnapshots.Add(new ItemSnapshotEntity { Id = new SnapshotId(Guid.NewGuid()), ItemId = id, Size = bytes, SnapshotSource = source, ModifiedUtc = (source == SnapshotSource.Remote ? remoteModified : null) ?? modified ?? now, ObservedUtc = now });
        await context.SaveChangesAsync(Token);

        return id;
    }

    private static async Task LinkAsync(PersistenceTestHost host, ItemId item, params TermId[] terms)
        => Ok(await host.Services.GetRequiredService<IFileClassificationStore>().ReplaceAutoLinksAsync([new ItemTermLinks(item, terms)], Token));

    private static async Task UpdateAsync(PersistenceTestHost host, Term term)
        => Ok(await host.Services.GetRequiredService<ITermStore>().UpdateAsync(term, Token));
}
