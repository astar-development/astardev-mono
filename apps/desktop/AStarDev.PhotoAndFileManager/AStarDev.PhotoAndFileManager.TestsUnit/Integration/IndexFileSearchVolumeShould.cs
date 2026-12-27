using System.Diagnostics;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Albums;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Search;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Integration;

/// <summary>Searches an index the size of a large library: 500,000 files with 8 tags each.</summary>
[Collection(LargePhotoIndexCollection.Name)]
public sealed class IndexFileSearchVolumeShould : IDisposable
{
    private const int Files = 500_000;
    private const int Terms = 1_000;
    private const string Hex = "printf('%08X-0000-4000-8000-000000000000', {0})";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task answer_each_search_of_half_a_million_files_in_under_a_second()
    {
        var database = await temporary.MigratedAsync();
        var english = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
        var watch = Stopwatch.StartNew();
        await SeedAsync(database);
        Report("seeded", watch);
        var search = new IndexFileSearch(database, english);
        watch.Restart();
        var options = (await search.OptionsAsync(Token)).ShouldBeOfType<Ok<SearchOptions, string>>().Value;
        Report("options", watch);
        // One term is on every file, as a file type is; the others are on about 3,500 each.
        var terms = options.Categories.SelectMany(category => category.Terms).ToList();
        var (common, rare) = (terms.MaxBy(term => term.FileCount)!, terms.MinBy(term => term.FileCount)!);
        common.FileCount.ShouldBe(Files);

        List<string> slow = [];
        async Task<int> TimeAsync(string label, FileSearchCriteria criteria)
        {
            var total = 0;
            // The fastest of three, so other work on the machine does not fail the test.
            foreach (var (page, skip) in new[] { ("first", 0), ("deep", 100_000) })
            {
                var fastest = TimeSpan.MaxValue;
                for (var attempt = 0; attempt < 3 && fastest >= Limit; attempt++)
                {
                    var started = Stopwatch.StartNew();
                    total = (await search.SearchAsync(criteria, skip, 100, Token)).ShouldBeOfType<Ok<FileSearchPage, string>>().Value.Total;
                    if (started.Elapsed < fastest) fastest = started.Elapsed;
                }

                TestContext.Current.TestOutputHelper?.WriteLine($"{label}, {page} page: {total} files in {fastest.TotalMilliseconds:F0} ms");
                if (fastest >= Limit) slow.Add($"{label}, {page} page: {fastest.TotalMilliseconds:F0} ms");
            }

            return total;
        }

        var everything = new FileSearchCriteria(PhotosOnly: false);
        foreach (var sort in Enum.GetValues<FileSearchSort>())
        foreach (var descending in new[] { false, true })
        {
            (await TimeAsync($"photos by {sort}, descending {descending}", new FileSearchCriteria(Sort: sort, Descending: descending))).ShouldBe(Files * 9 / 10);
            (await TimeAsync($"every file by {sort}, descending {descending}", everything with { Sort = sort, Descending = descending })).ShouldBe(Files);
        }

        (await TimeAsync("name words", new FileSearchCriteria("12 img"))).ShouldBeGreaterThan(0);
        (await TimeAsync("no such name", new FileSearchCriteria("nothing"))).ShouldBe(0);
        (await TimeAsync("name in folders by size", new FileSearchCriteria("holiday 49 img", IncludeFolders: true, Sort: FileSearchSort.Size))).ShouldBeGreaterThan(0);
        (await TimeAsync("rare term", everything with { TermIds = [rare.Id] })).ShouldBe(rare.FileCount);
        (await TimeAsync("term on every file", everything with { TermIds = [common.Id] })).ShouldBe(Files);
        (await TimeAsync("term on every file by category", everything with { TermIds = [common.Id], Sort = FileSearchSort.Category })).ShouldBe(Files);
        (await TimeAsync("term text", everything with { Term = "term 7" })).ShouldBeGreaterThan(0);
        (await TimeAsync("account", everything with { AccountId = options.Accounts[0].Id, Sort = FileSearchSort.Modified })).ShouldBe(Files / 2);
        (await TimeAsync("size range", everything with { SmallestSize = 1_000, LargestSize = 100_000_000 })).ShouldBeGreaterThan(0);
        (await TimeAsync("modified range", everything with { ModifiedFrom = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero) })).ShouldBeGreaterThan(0);
        (await TimeAsync("taken range", new FileSearchCriteria(TakenFrom: new DateTime(2010, 1, 1), TakenBefore: new DateTime(2025, 1, 1)))).ShouldBeGreaterThan(0);
        (await TimeAsync("every filter", new FileSearchCriteria("img 1", "type", true, true, true, options.Accounts[0].Id, 1, long.MaxValue, DateTimeOffset.UnixEpoch, DateTimeOffset.MaxValue, DateTime.MinValue, DateTime.MaxValue)
        {
            TermIds = [common.Id]
        })).ShouldBeGreaterThan(0);

        var store = new ClassificationStore(database);
        foreach (var (term, skip) in new[] { (common, 0), (common, 100_000), (rare, 0) })
        {
            var fastest = TimeSpan.MaxValue;
            for (var attempt = 0; attempt < 3 && fastest >= Limit; attempt++)
            {
                var started = Stopwatch.StartNew();
                var page = (await store.FilesOfTermAsync(term.Id, skip, 200, Token)).ShouldBeOfType<Ok<TermFilesPage, ClassificationError>>().Value;
                if (started.Elapsed < fastest) fastest = started.Elapsed;
                (page.Total, page.Files.Count).ShouldBe((term.FileCount, 200));
            }

            TestContext.Current.TestOutputHelper?.WriteLine($"files of a term on {term.FileCount} files from {skip}: {fastest.TotalMilliseconds:F0} ms");
            if (fastest >= Limit) slow.Add($"files of a term from {skip}: {fastest.TotalMilliseconds:F0} ms");
        }

        watch.Restart();
        (await store.FileCountsAsync(Token)).ShouldBeOfType<Ok<IReadOnlyDictionary<Guid, int>, ClassificationError>>().Value.Count.ShouldBe(Terms + 1);
        Report("file count of every term", watch);

        // The 1,000 files of one request, with a new tag each time.
        List<string> request;
        await using (var context = database.CreateContext())
        {
            request = [.. (await context.Photos.OrderBy(photo => photo.ItemId).Skip(200_000).Take(1_000).Select(photo => photo.LocalPath!).ToListAsync(Token))];
        }

        var fastestRequest = TimeSpan.MaxValue;
        for (var attempt = 0; attempt < 3 && fastestRequest >= Limit; attempt++)
        {
            var started = Stopwatch.StartNew();
            (await store.TagPathsAsync([.. request.Select(path => new PathTerms(path, [("Category 1", $"sent {attempt}")]))], Token)).ShouldBeOfType<Ok<HashSet<string>, ClassificationError>>().Value.Count.ShouldBe(1_000);
            if (started.Elapsed < fastestRequest) fastestRequest = started.Elapsed;
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"tag request for 1,000 files: {fastestRequest.TotalMilliseconds:F0} ms");
        if (fastestRequest >= Limit) slow.Add($"tag request: {fastestRequest.TotalMilliseconds:F0} ms");

        // An album's rules run on every photo; looking up each photo's tags took three minutes here, listing the tagged files takes a few seconds.
        var albums = new AlbumStore(database, TimeProvider.System);
        foreach (var rules in new[] { new AlbumRules(Category: "Category 1"), new AlbumRules(TermId: common.Id) }) _ = (await albums.CreateAsync("Album", rules, [], Token)).ShouldBeOfType<Ok<long, string>>();
        watch.Restart();
        (await albums.ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<AlbumSummary>, string>>().Value.ShouldAllBe(album => album.Count > 0);
        Report("albums by category and by term", watch);
        if (watch.Elapsed > TimeSpan.FromSeconds(30)) slow.Add($"albums: {watch.ElapsedMilliseconds} ms");

        watch.Restart();
        var figures = (await new IndexFileStatistics(database, english, TimeProvider.System).ReadAsync(null, false, 20, Token)).ShouldBeOfType<Ok<DashboardFigures, string>>().Value;
        Report("statistics", watch);
        (figures.Statistics.FileCount, figures.Statistics.UncategorisedCount).ShouldBe((Files, 0));

        slow.ShouldBeEmpty();
    }

    public void Dispose() => temporary.Dispose();

    private static void Report(string what, Stopwatch watch) => TestContext.Current.TestOutputHelper?.WriteLine($"{what} in {watch.ElapsedMilliseconds} ms");

    // Fills the tables with SQL; the triggers fill the search table as they do in use.
    private static async Task SeedAsync(PhotoDatabase database)
    {
        await using var context = database.CreateContext();
        await SeedFilesAsync(context);
        await RunAsync($"WITH RECURSIVE numbers(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM numbers WHERE n < 9) INSERT INTO Categories (Id, Name) SELECT {string.Format(CultureInfo.InvariantCulture, Hex, "n")}, 'Category ' || n FROM numbers");
        await RunAsync($"""
            WITH RECURSIVE numbers(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM numbers WHERE n < {Terms})
            INSERT INTO Terms (Id, Text, CategoryId, Source, Status)
            SELECT {string.Format(CultureInfo.InvariantCulture, Hex, "n")}, CASE n WHEN {Terms} THEN 'type' ELSE 'term ' || n END, {string.Format(CultureInfo.InvariantCulture, Hex, "n % 10")}, 'Seed', 'Active' FROM numbers
            """);
        await RunAsync($"""
            WITH RECURSIVE numbers(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM numbers WHERE n < {Files - 1}), tags(t) AS (VALUES (0), (1), (2), (3), (4), (5), (6), (7))
            INSERT INTO FileTags (ItemId, TermId, Origin)
            SELECT {string.Format(CultureInfo.InvariantCulture, Hex, "n")}, {string.Format(CultureInfo.InvariantCulture, Hex, $"CASE t WHEN 7 THEN {Terms} ELSE (n * 13 + t * 101) % {Terms} END")}, 'Automatic' FROM numbers, tags
            """);

        async Task RunAsync(string sql) => _ = await context.Database.ExecuteSqlRawAsync(sql, Token);
    }

    /// <summary>Adds the files, numbered from 0 in item id order. The context keeps its connection open with a large cache.</summary>
    internal static async Task SeedFilesAsync(PhotoIndexDbContext context)
    {
        await context.Database.OpenConnectionAsync(Token);
        _ = await context.Database.ExecuteSqlRawAsync("PRAGMA cache_size = -500000", Token);
        context.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        var required = await context.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Photos') WHERE \"notnull\" = 1 AND dflt_value IS NULL").ToListAsync(Token);
        // Added in id order, as CloudSync lists files and classification tags them; the names are in another order.
        var values = required.ToDictionary(name => name, name => name.EndsWith("State", StringComparison.Ordinal) ? "'Pending'" : "0");
        values["ItemId"] = string.Format(CultureInfo.InvariantCulture, Hex, "n");
        values["AccountId"] = "CASE n % 2 WHEN 0 THEN 'A0000000-0000-4000-8000-000000000000' ELSE 'B0000000-0000-4000-8000-000000000000' END";
        values["AccountName"] = "CASE n % 2 WHEN 0 THEN 'ada@example.com' ELSE 'bob@example.com' END";
        values["RelativePath"] = "'Pictures/Holiday ' || (n % 500) || '/A folder of the usual length for a real library/IMG_' || printf('%06d', (n * 31) % 500009) || CASE n % 10 WHEN 0 THEN '.pdf' ELSE '.jpg' END";
        values["LocalPath"] = "'/home/ada/OneDrive/' || " + values["RelativePath"];
        values["Kind"] = "CASE n % 10 WHEN 0 THEN 'Other' ELSE 'Image' END";
        values["Size"] = "(n * 7907) % 2000000000";
        values["DateTaken"] = "datetime('2000-01-01', '+' || (n % 9000) || ' days')";
        var (first, last) = (Binary(new DateTimeOffset(2005, 1, 1, 0, 0, 0, TimeSpan.Zero)), Binary(DateTimeOffset.UtcNow));
        values["ModifiedUtc"] = $"{first} + n * {(last - first) / Files / 2048 * 2048}";
        values["FirstSeenUtc"] = values["ModifiedUtc"];
        var sql = $"WITH RECURSIVE numbers(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM numbers WHERE n < {Files - 1}) INSERT INTO Photos ({string.Join(", ", values.Keys)}) SELECT {string.Join(", ", values.Values)} FROM numbers";
        _ = await context.Database.ExecuteSqlRawAsync(sql, Token);
    }

    // How EF stores a time with no offset.
    private static long Binary(DateTimeOffset time) => time.Ticks / 1000 << 11;
}
