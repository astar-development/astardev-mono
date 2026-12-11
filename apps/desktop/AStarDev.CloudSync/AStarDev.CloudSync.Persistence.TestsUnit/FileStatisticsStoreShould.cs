using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static AStarDev.CloudSync.Persistence.TestsUnit.ClassificationTestData;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class FileStatisticsStoreShould
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private static readonly long[] Floors = [1_000, 100, 0];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task count_and_total_files_only_leaving_out_folders_and_files_stored_nowhere()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        await AddAsync(host, job, "Pictures", local: 1, type: ItemType.Folder);
        await AddAsync(host, job, "Pictures/a.jpg", local: 10);
        await AddAsync(host, job, "Pictures/b.jpg", remote: 20);
        await AddAsync(host, job, "gone.jpg", local: ILocalObservationStore.DeletedSize);

        var statistics = await ReadAsync(host);

        (statistics.FileCount, statistics.TotalBytes).ShouldBe((2L, 30L));
    }

    [Fact]
    public async Task count_files_first_seen_since_the_start_of_today_this_week_and_this_month()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        await AddAsync(host, job, "today.jpg", local: 1, created: Now.AddHours(-1));
        await AddAsync(host, job, "week.jpg", local: 1, created: Now.AddDays(-2));
        await AddAsync(host, job, "month.jpg", local: 1, created: Now.AddDays(-8));
        await AddAsync(host, job, "older.jpg", local: 1, created: Now.AddDays(-40));

        var statistics = await ReadAsync(host, Criteria() with { TodayStart = Now.AddHours(-2), WeekStart = Now.AddDays(-3), MonthStart = Now.AddDays(-10) });

        (statistics.NewToday, statistics.NewThisWeek, statistics.NewThisMonth).ShouldBe((1L, 2L, 3L));
    }

    [Fact]
    public async Task count_files_first_seen_on_each_given_day_leaving_out_older_ones()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        await AddAsync(host, job, "older.jpg", local: 1, created: Now.AddDays(-4));
        await AddAsync(host, job, "first.jpg", local: 1, created: Now.AddDays(-3));
        await AddAsync(host, job, "second-a.jpg", local: 1, created: Now.AddDays(-1.5));
        await AddAsync(host, job, "second-b.jpg", local: 1, created: Now.AddDays(-1).AddTicks(-1));
        await AddAsync(host, job, "last.jpg", local: 1, created: Now.AddHours(-1));

        var statistics = await ReadAsync(host, Criteria() with { DayStarts = [Now.AddDays(-3), Now.AddDays(-2), Now.AddDays(-1)] });

        statistics.NewPerDay.ShouldBe([1L, 2L, 1L]);
    }

    [Fact]
    public async Task count_no_days_when_none_are_asked_for()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        await AddAsync(host, job, "a.jpg", local: 1, created: Now);

        var statistics = await ReadAsync(host);

        statistics.NewPerDay.ShouldBeEmpty();
    }

    [Fact]
    public async Task count_every_size_band_in_the_given_order_including_empty_ones()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        foreach (var (path, size) in new[] { ("a", 0L), ("b", 99L), ("c", 100L), ("d", 999L) })
            await AddAsync(host, job, path, local: size);

        var statistics = await ReadAsync(host);

        statistics.SizeBands.ShouldBe([new SizeBandCount(1_000, 0, 0), new SizeBandCount(100, 2, 1_099), new SizeBandCount(0, 2, 99)]);
    }

    [Fact]
    public async Task group_by_lower_case_extension_most_files_first()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        foreach (var (path, size) in new[] { ("a.JPG", 1L), ("b.jpg", 2L), ("c.png", 4L), ("README", 8L), ("d.tar.gz", 16L) })
            await AddAsync(host, job, path, local: size);

        var statistics = await ReadAsync(host);

        statistics.Extensions.ShouldBe([new ExtensionCount("jpg", 2, 3), new ExtensionCount("", 1, 8), new ExtensionCount("gz", 1, 16), new ExtensionCount("png", 1, 4)]);
    }

    [Fact]
    public async Task keep_only_files_with_the_given_extensions_ignoring_case()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        await AddAsync(host, job, "a.JPG", local: 1);
        await AddAsync(host, job, "b.heic", local: 2);
        await AddAsync(host, job, "c.txt", local: 4);

        var statistics = await ReadAsync(host, Criteria() with { Extensions = ["jpg", "heic"] });

        (statistics.FileCount, statistics.TotalBytes).ShouldBe((2L, 3L));
        statistics.Extensions.Select(extension => extension.Extension).ShouldBe(["heic", "jpg"]);
    }

    [Fact]
    public async Task keep_only_the_files_of_the_chosen_account()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var first = await JobAsync(host);
        var second = await OtherJobAsync(host);
        await AddAsync(host, first, "a.jpg", local: 1);
        await AddAsync(host, second, "b.jpg", local: 2);
        await AddAsync(host, second, "c.jpg", local: 4);

        var statistics = await ReadAsync(host, Criteria() with { Account = Option.Some(second.AccountId) });

        (statistics.FileCount, statistics.TotalBytes).ShouldBe((2L, 6L));
        statistics.LargestFiles.Select(file => file.Path.Value).ShouldBe(["c.jpg", "b.jpg"]);
    }

    [Fact]
    public async Task list_the_largest_files_with_their_account_biggest_first()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        foreach (var (path, size) in new[] { ("small", 1L), ("big", 300L), ("middle", 20L) })
            await AddAsync(host, job, path, local: size);

        var statistics = await ReadAsync(host, Criteria() with { LargestCount = 2 });

        statistics.LargestFiles.Select(file => (file.Path.Value, file.Size)).ShouldBe([("big", 300L), ("middle", 20L)]);
        statistics.LargestFiles.ShouldAllBe(file => file.AccountName.Length > 0);
    }

    [Fact]
    public async Task count_each_file_once_per_category_of_its_active_terms_and_count_the_uncategorised()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var colour = await AddCategoryAsync(host, "Colour", Token);
        var place = await AddCategoryAsync(host, "Place", Token);
        var red = await AddTermAsync(host, colour.Id, "red", Token);
        var blue = await AddTermAsync(host, colour.Id, "blue", Token);
        var york = await AddTermAsync(host, place.Id, "york", Token);
        await LinkAsync(host, await AddAsync(host, job, "a", local: 1), red.Id, blue.Id, york.Id);
        await LinkAsync(host, await AddAsync(host, job, "b", local: 1), blue.Id);
        await AddAsync(host, job, "c", local: 1);
        await UpdateAsync(host, york with { Status = TermStatus.Ignored });

        var statistics = await ReadAsync(host);

        statistics.Categories.ShouldBe([new CategoryCount("Colour", 2)]);
        statistics.Uncategorised.ShouldBe(1);
    }

    [Fact]
    public async Task answer_zeros_when_there_are_no_files()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);

        var statistics = await ReadAsync(host);

        (statistics.FileCount, statistics.TotalBytes, statistics.NewToday, statistics.Uncategorised).ShouldBe((0L, 0L, 0L, 0L));
        statistics.SizeBands.ShouldAllBe(band => band.FileCount == 0);
        statistics.LargestFiles.ShouldBeEmpty();
        statistics.Extensions.ShouldBeEmpty();
        statistics.Categories.ShouldBeEmpty();
    }

    private static FileStatisticsCriteria Criteria() => new(Option.None<AccountId>(), [], Now.AddDays(-1), Now.AddDays(-7), Now.AddDays(-30), Floors, 20);

    private static async Task<FileStatistics> ReadAsync(PersistenceTestHost host, FileStatisticsCriteria? criteria = null)
        => (await host.Services.GetRequiredService<IFileStatisticsStore>().ReadAsync(criteria ?? Criteria(), Token)).ShouldBeOfType<Ok<FileStatistics, StoreError>>().Value;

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

    private static async Task<ItemId> AddAsync(PersistenceTestHost host, SyncJob job, string path, long? local = null, long? remote = null, ItemType type = ItemType.File, DateTimeOffset? created = null)
    {
        var id = new ItemId(Guid.NewGuid());
        var when = created ?? Now;
        await using var context = await ContextAsync(host);
        context.Items.Add(new ItemEntity { Id = id, SyncJobId = job.Id, ItemType = type, RemoteItemId = new RemoteItemId(id.Value.ToString()), LocalPath = new RelativePath(path), IsOnDisk = local >= 0, CreatedUtc = when, UpdatedUtc = when });
        foreach (var (size, source) in new[] { (local, SnapshotSource.Local), (remote, SnapshotSource.Remote) })
            if (size is { } bytes) context.ItemSnapshots.Add(new ItemSnapshotEntity { Id = new SnapshotId(Guid.NewGuid()), ItemId = id, Size = bytes, SnapshotSource = source, ModifiedUtc = when, ObservedUtc = when });
        await context.SaveChangesAsync(Token);

        return id;
    }

    private static async Task LinkAsync(PersistenceTestHost host, ItemId item, params TermId[] terms)
        => Ok(await host.Services.GetRequiredService<IFileClassificationStore>().ReplaceAutoLinksAsync([new ItemTermLinks(item, terms)], Token));

    private static async Task UpdateAsync(PersistenceTestHost host, Term term)
        => Ok(await host.Services.GetRequiredService<ITermStore>().UpdateAsync(term, Token));
}
