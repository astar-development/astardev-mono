using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class DropClassificationShould
{
    private const string PreviousMigration = "20261212160057_AddFileSearchPath";

    private static readonly string[] SyncTables = ["Items", "ItemSnapshots", "KnownSnapshots", "RemovedItems", "ChangeCounter", "DeltaStates", "SyncJobs", "Accounts"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task drop_the_classification_tables_their_triggers_the_search_columns_and_the_thumbnail_settings()
    {
        await using var host = await SeededAsync();

        await UpgradeAsync(host);

        (await QueryAsync(host, "SELECT name AS Value FROM sqlite_master WHERE type = 'table' AND name IN ('Categories', 'Terms', 'FileLinks', 'ClassificationState')")).ShouldBeEmpty();
        (await QueryAsync(host, "SELECT name AS Value FROM sqlite_master WHERE type = 'trigger' ORDER BY name")).ShouldBe([
            "Changes_ItemAdded", "Changes_ItemChanged", "Changes_ItemRemoved", "Changes_SnapshotAdded", "Changes_SnapshotChanged", "Changes_SnapshotRemoved",
            "FileSearch_ItemAdded", "FileSearch_ItemChanged", "FileSearch_SnapshotAdded", "FileSearch_SnapshotChanged", "FileSearch_SnapshotRemoved"]);
        (await QueryAsync(host, "SELECT name AS Value FROM pragma_table_info('FileSearch') ORDER BY cid")).ShouldBe(["ItemId", "Name", "Size"]);
        (await QueryAsync(host, "SELECT name AS Value FROM sqlite_master WHERE type = 'index' AND name IN ('IX_ItemSnapshots_Size_Hash') OR name LIKE 'IX_FileSearch%'")).ShouldBeEmpty();
        (await QueryAsync(host, "SELECT Name || '=' || Value AS Value FROM Settings")).ShouldBe(["theme=Light"]);
        (await QueryAsync(host, "SELECT \"table\" AS Value FROM pragma_foreign_key_check")).ShouldBeEmpty();
    }

    [Fact]
    public async Task leave_every_file_the_sync_state_and_the_change_cursor_as_they_were()
    {
        await using var host = await SeededAsync();
        var before = await DumpAsync(host);

        await UpgradeAsync(host);

        (await DumpAsync(host)).ShouldBe(before);
        before.Count(row => row.StartsWith("Items:", StringComparison.Ordinal)).ShouldBe(3);
        before.Count(row => row.StartsWith("RemovedItems:", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task still_list_every_file_and_only_what_changed_after_a_cursor_from_before_the_upgrade()
    {
        await using var host = await SeededAsync();
        var cursor = long.Parse((await QueryAsync(host, "SELECT CAST(Value AS TEXT) AS Value FROM ChangeCounter"))[0], System.Globalization.CultureInfo.InvariantCulture);

        await UpgradeAsync(host);

        Listed(await ListAsync(host, Option.None<long>())).ShouldBe([("Pictures/beach.jpg", 10), ("notes.txt", 20), ("online.jpg", 30)], ignoreOrder: true);
        (await ListAsync(host, Option.Some(cursor))).Entries.ShouldBeEmpty();

        await ExecuteAsync(host, "UPDATE Items SET LocalPath = 'Pictures/sea.png' WHERE LocalPath = 'Pictures/beach.jpg'");
        await ExecuteAsync(host, "UPDATE ItemSnapshots SET Size = 21 WHERE Size = 20");
        await ExecuteAsync(host, "DELETE FROM Items WHERE LocalPath = 'online.jpg'");
        await ExecuteAsync(host, "INSERT INTO Items (Id, SyncJobId, ItemType, RemoteItemId, LocalPath, CreatedUtc, UpdatedUtc, IsOnDisk) SELECT 'D0000000-0000-0000-0000-000000000009', Id, 'File', 'r9', 'new.jpg', 0, 0, 1 FROM SyncJobs");
        await ExecuteAsync(host, "INSERT INTO ItemSnapshots (Id, ItemId, Size, ModifiedUtc, ObservedUtc, SnapshotSource) VALUES ('E0000000-0000-0000-0000-000000000009', 'D0000000-0000-0000-0000-000000000009', 40, 0, 0, 'Local')");

        var changed = await ListAsync(host, Option.Some(cursor));
        Listed(changed).ShouldBe([("Pictures/sea.png", 10), ("notes.txt", 21), ("new.jpg", 40)], ignoreOrder: true);
        changed.Entries.Count(entry => entry.File is Option<ListedImageFile>.None).ShouldBe(1);
        (await QueryAsync(host, "SELECT Name AS Value FROM FileSearch ORDER BY Name")).ShouldBe(["new.jpg", "notes.txt", "sea.png"]);
    }

    private static async Task<PersistenceTestHost> SeededAsync()
    {
        var host = PersistenceTestHost.Create();
        Directory.CreateDirectory(Path.GetDirectoryName(host.DatabasePath)!);
        await using (var context = await ContextAsync(host)) await context.GetService<IMigrator>().MigrateAsync(PreviousMigration, Token);
        await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        foreach (var statement in Seed) await ExecuteAsync(host, statement);

        return host;
    }

    // Raw SQL, because the entities describe the schema after the upgrade.
    private static readonly string[] Seed =
    [
        """
        INSERT INTO Items (Id, SyncJobId, ItemType, RemoteItemId, LocalPath, CreatedUtc, UpdatedUtc, IsOnDisk)
            SELECT 'D0000000-0000-0000-0000-00000000000' || n, Id, 'File', 'r' || n, path, 0, 0, disk
            FROM SyncJobs, (SELECT 1 AS n, 'Pictures/beach.jpg' AS path, 1 AS disk UNION ALL SELECT 2, 'notes.txt', 1 UNION ALL SELECT 3, 'online.jpg', 0 UNION ALL SELECT 4, 'gone.jpg', 1)
        """,
        """
        INSERT INTO ItemSnapshots (Id, ItemId, Size, Hash, ModifiedUtc, ObservedUtc, SnapshotSource) VALUES
            ('E0000000-0000-0000-0000-000000000001', 'D0000000-0000-0000-0000-000000000001', 10, 'hash', 5, 5, 'Local'),
            ('E0000000-0000-0000-0000-000000000002', 'D0000000-0000-0000-0000-000000000002', 20, NULL, 5, 5, 'Local'),
            ('E0000000-0000-0000-0000-000000000003', 'D0000000-0000-0000-0000-000000000003', 30, NULL, 5, 5, 'Remote')
        """,
        "INSERT INTO KnownSnapshots (ItemId, SyncJobId, Path, Size, ModifiedUtc) SELECT 'D0000000-0000-0000-0000-000000000001', Id, 'Pictures/beach.jpg', 10, 5 FROM SyncJobs",
        "INSERT INTO Categories (Id, Name) VALUES ('C0000000-0000-0000-0000-000000000001', 'Place')",
        "INSERT INTO Terms (Id, Text, CategoryId, Source, Status) VALUES ('70000000-0000-0000-0000-000000000001', 'beach', 'C0000000-0000-0000-0000-000000000001', 'User', 'Active')",
        "INSERT INTO FileLinks (ItemId, TermId, Origin) SELECT Id, '70000000-0000-0000-0000-000000000001', 'User' FROM Items",
        "INSERT INTO ClassificationState (Name, Value) VALUES ('seed-version', '1')",
        "INSERT INTO Settings (Name, Value) VALUES ('theme', 'Light'), ('search.thumbnails', 'false'), ('search.thumbnail-size', '96'), ('duplicates.thumbnail-size', '96')",
        "DELETE FROM Items WHERE LocalPath = 'gone.jpg'"
    ];

    private static async Task UpgradeAsync(PersistenceTestHost host)
        => (await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token)).ShouldBeOfType<Ok<Unit, DatabaseError>>();

    private static async Task<List<string>> DumpAsync(PersistenceTestHost host)
    {
        var dump = new List<string>();
        foreach (var table in SyncTables)
        {
            var columns = await QueryAsync(host, $"SELECT name AS Value FROM pragma_table_info('{table}') ORDER BY name");
            dump.AddRange(await QueryAsync(host, $"SELECT '{table}:' || json_array({string.Join(", ", columns.Select(column => $"\"{column}\""))}) AS Value FROM {table} ORDER BY 1"));
        }

        return dump;
    }

    private static IEnumerable<(string Path, long Size)> Listed(ImageFileListing listing)
        => listing.Entries.Select(entry => entry.File).OfType<Option<ListedImageFile>.Some>().Select(file => (file.Value.Path.Value, file.Value.Size));

    private static async Task<ImageFileListing> ListAsync(PersistenceTestHost host, Option<long> since)
        => (await host.Services.GetRequiredService<IImageFileStore>().ListAsync(new ImageFileCriteria(Option.None<ItemId>(), since, [], 100, AllExcept: true), Token)).ShouldBeOfType<Ok<ImageFileListing, StoreError>>().Value;

    private static async Task<List<string>> QueryAsync(PersistenceTestHost host, string sql)
    {
        await using var context = await ContextAsync(host);

        return await context.Database.SqlQueryRaw<string>(sql).ToListAsync(Token);
    }

    private static async Task ExecuteAsync(PersistenceTestHost host, string sql)
    {
        await using var context = await ContextAsync(host);
        await context.Database.ExecuteSqlRawAsync(sql, Token);
    }

    private static Task<CloudSyncDbContext> ContextAsync(PersistenceTestHost host) => host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
}
