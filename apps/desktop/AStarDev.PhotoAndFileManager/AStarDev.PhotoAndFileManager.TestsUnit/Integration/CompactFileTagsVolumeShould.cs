using System.Diagnostics;
using System.Globalization;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Integration;

/// <summary>Moves the tags of a large library to integer keys: 500,000 files with 4.4 million tags.</summary>
[Collection(LargePhotoIndexCollection.Name)]
[Trait("Speed", "Slow")]
public sealed class CompactFileTagsVolumeShould : IDisposable
{
    private const string Before = "20261227144516_DropClassificationColumns";
    private const int Files = 500_000;
    private const int Terms = 1_000;
    private const int Tags = 4_400_000;
    private const long SizeLimit = 200_000_000;

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task keep_every_tag_in_under_200_megabytes_through_the_migration_and_a_vacuum()
    {
        var watch = Stopwatch.StartNew();
        await SeedOldAsync();
        Report($"seeded; FileTags {await TagBytesAsync() / 1_000_000} MB, {Sizes()}", watch);
        const string oldTags = "FileTags g JOIN Photos p ON p.ItemId = g.ItemId JOIN Terms t ON t.Id = g.TermId";
        var (counts, sample) = (await CountsAsync(oldTags), await SampleAsync(oldTags));
        watch.Restart();

        _ = await temporary.MigratedAsync();

        // The connection pool keeps the file open, so the write-ahead log still has its largest size.
        Report($"migrated; FileTags {await TagBytesAsync() / 1_000_000} MB, {Sizes()}", watch);
        await ShouldHoldTheTagsAsync(counts, sample);
        (await TagBytesAsync()).ShouldBeLessThan(SizeLimit);

        watch.Restart();
        await using (var context = temporary.Database.CreateContext()) _ = await context.Database.ExecuteSqlRawAsync("VACUUM", Token);
        Report($"vacuumed; {Sizes()}", watch);
        await ShouldHoldTheTagsAsync(counts, sample);
    }

    public void Dispose() => temporary.Dispose();

    private static void Report(string what, Stopwatch watch) => TestContext.Current.TestOutputHelper?.WriteLine($"{what} in {watch.ElapsedMilliseconds} ms");

    private async Task ShouldHoldTheTagsAsync(List<string> counts, List<string> sample)
    {
        const string newTags = "FileTags g JOIN Photos p ON p.FileKey = g.FileKey JOIN Terms t ON t.TermKey = g.TermKey";
        (await QueryAsync("SELECT CAST(count(*) AS TEXT) AS Value FROM FileTags")).ShouldBe([Tags.ToString(CultureInfo.InvariantCulture)]);
        (await CountsAsync(newTags)).ShouldBe(counts);
        (await SampleAsync(newTags)).ShouldBe(sample);
    }

    // How many tags each term has, from each origin.
    private Task<List<string>> CountsAsync(string tags) => QueryAsync($"SELECT t.Text || g.Origin || count(*) AS Value FROM {tags} GROUP BY t.Id, g.Origin ORDER BY 1");

    // Every tag of one file in five hundred.
    private Task<List<string>> SampleAsync(string tags) => QueryAsync($"SELECT p.ItemId || t.Id || g.Origin AS Value FROM {tags} WHERE p.RelativePath LIKE 'Pictures/Holiday 7/%' ORDER BY 1");

    // What dropping the table and its index would free; the drop is undone.
    private async Task<long> TagBytesAsync()
    {
        await using var context = temporary.Database.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var before = await FreePagesAsync();
        _ = await context.Database.ExecuteSqlRawAsync("DROP TABLE FileTags", Token);

        return (await FreePagesAsync() - before) * await context.Database.SqlQueryRaw<long>("SELECT page_size AS Value FROM pragma_page_size").SingleAsync(Token);

        Task<long> FreePagesAsync() => context.Database.SqlQueryRaw<long>("SELECT freelist_count AS Value FROM pragma_freelist_count").SingleAsync(Token);
    }

    private string Sizes()
    {
        var (file, log) = (new FileInfo(temporary.Database.Path), new FileInfo(temporary.Database.Path + "-wal"));

        return $"photos.db {file.Length / 1_000_000} MB, write-ahead log {(log.Exists ? log.Length / 1_000_000 : 0)} MB";
    }

    private async Task SeedOldAsync()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(temporary.Database.Path)!);
        await using var context = temporary.Database.CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(Before, Token);
        await RunAsync("PRAGMA journal_mode = WAL");
        // The search rows do not matter here, and keeping them in step takes most of the time.
        var trigger = (await QueryAsync("SELECT sql AS Value FROM sqlite_master WHERE name = 'FileSearch_TagAdded'")).Single();
        await RunAsync("DROP TRIGGER FileSearch_TagAdded");
        await IndexFileSearchVolumeShould.SeedFilesAsync(context);
        await RunAsync($"INSERT INTO Categories (Id, Name) VALUES ({Id("0")}, 'Category')");
        await RunAsync($"WITH RECURSIVE numbers(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM numbers WHERE n < {Terms - 1}) INSERT INTO Terms (Id, Text, CategoryId, Source, Status) SELECT {Id("n")}, 'term ' || n, {Id("0")}, 'Seed', 'Active' FROM numbers");
        await RunAsync($"""
            WITH RECURSIVE numbers(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM numbers WHERE n < {Files - 1}), tags(t) AS (VALUES (0), (1), (2), (3), (4), (5), (6), (7), (8))
            INSERT INTO FileTags (ItemId, TermId, Origin)
            SELECT {Id("n")}, {Id($"(n * 13 + t * 101) % {Terms}")}, CASE t WHEN 0 THEN 'User' ELSE 'Automatic' END FROM numbers, tags WHERE t < 8 OR n % 10 < 8
            """);
        await RunAsync(trigger);
        // Emptied, so its size afterwards is what the migration wrote.
        await RunAsync("PRAGMA wal_checkpoint(TRUNCATE)");

        async Task RunAsync(string sql) => _ = await context.Database.ExecuteSqlRawAsync(sql, Token);
    }

    private static string Id(string number) => $"printf('%08X-0000-4000-8000-000000000000', {number})";

    private async Task<List<string>> QueryAsync(string sql)
    {
        await using var context = temporary.Database.CreateContext();

        return await context.Database.SqlQueryRaw<string>(sql).ToListAsync(Token);
    }
}
