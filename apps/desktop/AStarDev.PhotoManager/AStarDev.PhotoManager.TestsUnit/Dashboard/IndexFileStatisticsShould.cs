using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Classification;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.TestsUnit.Classification;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoManager.TestsUnit.Dashboard;

/// <summary>The cases of CloudSync's <c>FileStatisticsStoreShould</c>, answered from the photo index.</summary>
public sealed class IndexFileStatisticsShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly Guid Ada = Guid.NewGuid();
    private static readonly Guid Bob = Guid.NewGuid();

    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(2), "test", "test");

    // A Sunday, 01:00 in the zone, so it is still Saturday in UTC.
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 1, 0, 0, TimeSpan.FromHours(2));
    private static readonly DateTimeOffset Midnight = new(2026, 12, 13, 0, 0, 0, TimeSpan.FromHours(2));

    private readonly ClassificationFixture fixture = new();
    private readonly FakeTimeProvider time = new(Now);

    public IndexFileStatisticsShould() => time.SetLocalTimeZone(Zone);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task count_and_total_every_kind_of_file()
    {
        await AddAsync(("a.jpg", 10), ("b.mp4", 20), ("c.pdf", 30));

        var statistics = await ReadAsync();

        (statistics.FileCount, statistics.TotalBytes).ShouldBe((3L, 60L));
    }

    [Fact]
    public async Task count_files_first_seen_since_local_midnight_today_on_monday_and_on_the_first_of_the_month()
    {
        foreach (var seen in new[] { Midnight, Midnight.AddTicks(-1000), Midnight.AddDays(-6), Midnight.AddDays(-6).AddTicks(-1000), Midnight.AddDays(-12), Midnight.AddDays(-12).AddTicks(-1000), Now.AddHours(1) })
            _ = await AddAsync("a.jpg", seen: seen);

        (await ReadAsync()).NewFiles.ShouldBe(new NewFilesView(2, 4, 6));
    }

    [Fact]
    public async Task count_every_day_of_a_long_month_as_this_month()
    {
        time.SetUtcNow(new DateTimeOffset(2027, 1, 31, 12, 0, 0, TimeSpan.Zero));
        _ = await AddAsync("a.jpg", seen: new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.FromHours(2)));

        var statistics = await ReadAsync();

        (statistics.NewFiles.ThisMonth, statistics.NewFilesByDay.Sum(day => day.FileCount)).ShouldBe((1L, 0L));
    }

    [Fact]
    public async Task count_files_first_seen_on_each_of_the_last_30_days_oldest_first()
    {
        foreach (var seen in new[] { Midnight.AddDays(-29), Midnight.AddDays(-29).AddTicks(-1000), Midnight.AddDays(-1), Midnight.AddTicks(-1000), Midnight }) _ = await AddAsync("a.jpg", seen: seen);

        var days = (await ReadAsync()).NewFilesByDay;

        (days.Count, days[0].Day, days[^1].Day).ShouldBe((30, new DateOnly(2026, 11, 14), new DateOnly(2026, 12, 13)));
        days.Where(day => day.FileCount > 0).Select(day => (day.Day.Day, day.FileCount)).ShouldBe([(14, 1L), (12, 2L), (13, 1L)]);
    }

    [Fact]
    public async Task count_every_size_band_largest_first_including_empty_ones()
    {
        await AddAsync(("a", 0), ("b", 99_999), ("c", 100_000), ("d", 999_999), ("e", 100_000_000));

        (await ReadAsync()).SizeBands.ShouldBe(
        [
            new SizeBandView(1_000_000_000, null, 0, 0), new SizeBandView(100_000_000, 1_000_000_000, 1, 100_000_000), new SizeBandView(10_000_000, 100_000_000, 0, 0),
            new SizeBandView(1_000_000, 10_000_000, 0, 0), new SizeBandView(100_000, 1_000_000, 2, 1_099_999), new SizeBandView(0, 100_000, 2, 99_999)
        ]);
    }

    [Fact]
    public async Task group_by_lower_case_extension_most_files_first()
    {
        await AddAsync(("a.JPG", 1), ("b.jpg", 2), ("c.png", 4), ("README", 8), ("d.tar.gz", 16));

        (await ReadAsync()).Types.ShouldBe([new FileTypeView("jpg", 2, 3), new FileTypeView("", 1, 8), new FileTypeView("gz", 1, 16), new FileTypeView("png", 1, 4)]);
    }

    [Fact]
    public async Task list_the_50_types_with_most_files_and_still_count_the_rest()
    {
        await AddAsync([.. Enumerable.Range(0, 51).Select(number => ($"a.x{number}", 1L))]);

        var statistics = await ReadAsync();

        (statistics.Types.Count, statistics.FileCount).ShouldBe((50, 51L));
    }

    [Fact]
    public async Task count_photos_only_when_asked()
    {
        var colour = await fixture.AddCategoryAsync("Colour");
        var red = await fixture.AddTermAsync("red", colour.Id);
        await TagAsync(await AddAsync("a.jpg", 1), red.Id);
        await TagAsync(await AddAsync("c.txt", 4), red.Id);
        _ = await AddAsync("b.mp4", 2);

        var statistics = await ReadAsync(photosOnly: true);

        (statistics.FileCount, statistics.TotalBytes, statistics.UncategorisedCount).ShouldBe((1L, 1L, 0L));
        statistics.Types.Select(type => type.Extension).ShouldBe(["jpg"]);
        statistics.Categories.ShouldBe([new CategoryCountView("Colour", 1)]);
    }

    [Fact]
    public async Task count_only_the_files_of_the_chosen_account_and_list_every_account()
    {
        var colour = await fixture.AddCategoryAsync("Colour");
        var red = await fixture.AddTermAsync("red", colour.Id);
        await TagAsync(await AddAsync("a.jpg", 1), red.Id);
        await TagAsync(await AddAsync("b.jpg", 2, Bob), red.Id);
        _ = await AddAsync("c.jpg", 4, Bob);

        var figures = await FiguresAsync(Bob);

        (figures.Statistics.FileCount, figures.Statistics.TotalBytes, figures.Statistics.UncategorisedCount).ShouldBe((2L, 6L, 1L));
        figures.Statistics.LargestFiles.Select(file => (file.Path, file.AccountName)).ShouldBe([("c.jpg", "bob@example.com"), ("b.jpg", "bob@example.com")]);
        figures.Statistics.Categories.ShouldBe([new CategoryCountView("Colour", 1)]);
        figures.Accounts.Select(account => account.Name).ShouldBe(["ada@example.com", "bob@example.com"]);
    }

    [Fact]
    public async Task list_as_many_of_the_largest_files_as_asked_biggest_first()
    {
        await AddAsync(("small", 1), ("big", 300), ("middle", 20));

        var statistics = (await FiguresAsync(largest: 2)).Statistics;

        statistics.LargestFiles.Select(file => (file.Path, file.Size, file.AccountName)).ShouldBe([("big", 300L, "ada@example.com"), ("middle", 20L, "ada@example.com")]);
    }

    [Fact]
    public async Task count_each_file_once_per_category_of_its_active_terms_and_count_the_uncategorised()
    {
        var colour = await fixture.AddCategoryAsync("Colour");
        var place = await fixture.AddCategoryAsync("Place");
        var scene = await fixture.AddCategoryAsync("Scene");
        var red = await fixture.AddTermAsync("red", colour.Id);
        var blue = await fixture.AddTermAsync("blue", colour.Id);
        var york = await fixture.AddTermAsync("york", place.Id, status: TermStatus.Ignored);
        var beach = await fixture.AddTermAsync("beach", scene.Id);
        await TagAsync(await AddAsync("a"), red.Id, blue.Id, york.Id, beach.Id);
        await TagAsync(await AddAsync("b"), blue.Id);
        await TagAsync(await AddAsync("c"), york.Id);

        var statistics = await ReadAsync();

        statistics.Categories.ShouldBe([new CategoryCountView("Colour", 2), new CategoryCountView("Scene", 1)]);
        statistics.UncategorisedCount.ShouldBe(1);
    }

    [Fact]
    public async Task answer_zeros_when_there_are_no_files()
    {
        var statistics = await ReadAsync();

        (statistics.FileCount, statistics.TotalBytes, statistics.NewFiles, statistics.UncategorisedCount).ShouldBe((0L, 0L, new NewFilesView(0, 0, 0), 0L));
        (statistics.SizeBands.Count, statistics.SizeBands.Sum(band => band.FileCount), statistics.NewFilesByDay.Count).ShouldBe((6, 0L, 30));
        (statistics.LargestFiles.Count, statistics.Types.Count, statistics.Categories.Count).ShouldBe((0, 0, 0));
    }

    [Fact]
    public async Task say_why_the_index_could_not_be_read()
    {
        await fixture.ExecuteAsync("DROP TABLE FileSearch");

        var failure = (await Statistics().ReadAsync(null, false, 20, Token)).ShouldBeOfType<Fail<DashboardFigures, StatisticsFailure>>().Error;

        (failure.Message.StartsWith("The statistics could not be loaded: ", StringComparison.Ordinal), failure.RetrySoon).ShouldBe((true, false), failure.Message);
    }

    public void Dispose() => fixture.Dispose();

    private IndexFileStatistics Statistics() => new(fixture.Database, English, time);

    private async Task<FileStatisticsView> ReadAsync(bool photosOnly = false) => (await FiguresAsync(photosOnly: photosOnly)).Statistics;

    private async Task<DashboardFigures> FiguresAsync(Guid? account = null, bool photosOnly = false, int largest = 20)
        => (await Statistics().ReadAsync(account, photosOnly, largest, Token)).ShouldBeOfType<Ok<DashboardFigures, StatisticsFailure>>().Value;

    private async Task AddAsync(params (string Path, long Size)[] files)
    {
        foreach (var (path, size) in files) _ = await AddAsync(path, size);
    }

    private async Task<Guid> AddAsync(string path, long size = 1, Guid? account = null, DateTimeOffset? seen = null)
    {
        _ = (await fixture.Database.MigrateAsync(Token)).ShouldBeOfType<Ok<Unit, string>>();
        await using var context = fixture.Database.CreateContext();
        var owner = account ?? Ada;
        var photo = new Photo
        {
            ItemId = Guid.NewGuid(), AccountId = owner, AccountName = owner == Ada ? "ada@example.com" : "bob@example.com", RelativePath = path, Size = size, FirstSeenUtc = (seen ?? Now).ToUniversalTime(),
            Kind = Path.GetExtension(path) switch { ".jpg" => FileKind.Image, ".mp4" => FileKind.Video, _ => FileKind.Other }
        };
        _ = context.Photos.Add(photo);
        _ = await context.SaveChangesAsync(Token);

        return photo.ItemId;
    }

    private async Task TagAsync(Guid item, params Guid[] terms)
    {
        foreach (var term in terms) _ = ClassificationFixture.Ok(await fixture.Store.AddUserTagAsync(item, term, Token));
    }
}
