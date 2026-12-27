using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

/// <summary>Upgrades and downgrades a database with photos, tags and search rows across the migration that drops the old columns.</summary>
public sealed class DropClassificationColumnsShould : IDisposable
{
    private const string Before = "20261227122606_AddFileSearch";
    private const string After = "20261227144516_DropClassificationColumns";

    private static readonly Guid Beach = new("0000000A-0000-4000-8000-000000000000");
    private static readonly Guid Notes = new("0000000B-0000-4000-8000-000000000000");
    private static readonly string[] Columns = ["Categories", "Places", "TermIds"];

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task keep_every_photo_tag_search_row_and_working_trigger()
    {
        var (triggers, indexes) = await SeedOldAsync();

        await MigrateAsync(After);

        (await ColumnsAsync()).ShouldBeEmpty();
        (await SchemaAsync("trigger")).ShouldBe(triggers);
        triggers.Count(sql => sql.Contains("FileSearch_", StringComparison.Ordinal)).ShouldBe(6);
        (await SchemaAsync("index")).ShouldBe(indexes);
        await ShouldHoldTheSeedAsync();
        await ShouldFollowEveryChangeAsync();
    }

    [Fact]
    public async Task put_empty_columns_back_on_a_downgrade_and_list_every_file_again()
    {
        var (triggers, _) = await SeedOldAsync();
        await MigrateAsync(After);
        await RunAsync("UPDATE SyncState SET ChangeCursor = 40, RunChangeCursor = 41, RunSinceChange = 40, RunAfterItemId = 'A'");

        await MigrateAsync(Before);

        (await ColumnsAsync()).ShouldBe(Columns);
        (await QueryAsync("SELECT TermIds || Categories || Places AS Value FROM Photos")).ShouldBe(["[][][]", "[][][]"]);
        (await QueryAsync("SELECT coalesce(ChangeCursor, RunChangeCursor, RunSinceChange, RunAfterItemId, 'none') || ':' || RunNumber AS Value FROM SyncState")).ShouldBe(["none:3"]);
        (await SchemaAsync("trigger")).ShouldBe(triggers);
        await ShouldHoldTheSeedAsync();

        await MigrateAsync(After);

        (await ColumnsAsync()).ShouldBeEmpty();
        await ShouldHoldTheSeedAsync();
        await ShouldFollowEveryChangeAsync();
    }

    public void Dispose() => temporary.Dispose();

    private async Task<(List<string> Triggers, List<string> Indexes)> SeedOldAsync()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(temporary.Database.Path)!);
        await MigrateAsync(Before);
        await using (var context = temporary.Database.CreateContext())
        {
            await TemporaryPhotoDatabase.InsertBeforeUpgradeAsync(context, Beach, "Paris/beach.jpg", new()
            {
                ["TermIds"] = "[\"1\"]", ["Categories"] = "[\"Place\"]", ["Places"] = "[\"paris\"]", ["CameraModel"] = "X100", ["DateTaken"] = "2024-07-14 10:00:00", ["DateTakenEstimated"] = 0
            });
            await TemporaryPhotoDatabase.InsertBeforeUpgradeAsync(context, Notes, "notes.pdf", new() { ["Kind"] = "Other" });
            await TemporaryPhotoDatabase.TagBeforeUpgradeAsync(context, Beach, "Place", "paris");
            await TemporaryPhotoDatabase.TagBeforeUpgradeAsync(context, Beach, "Scene", "beach");
            await TemporaryPhotoDatabase.TagBeforeUpgradeAsync(context, Notes, "Scene", "paper");
        }

        await RunAsync("INSERT INTO SyncState (Id, ChangeCursor, RunNumber) VALUES (1, 40, 3)");
        await RunAsync($"INSERT INTO PhotoTags (ItemId, Category, Term, Score, Sent) VALUES ('{Beach.ToString().ToUpperInvariant()}', 'Scene', 'beach', 0.9, 1)");
        await RunAsync($"INSERT INTO PersonTags (ItemId, Name) VALUES ('{Beach.ToString().ToUpperInvariant()}', 'Anna')");

        return (await SchemaAsync("trigger"), await SchemaAsync("index"));
    }

    private async Task ShouldHoldTheSeedAsync()
    {
        (await QueryAsync("SELECT RelativePath || '|' || ifnull(CameraModel, '') || '|' || ifnull(TimelineDate, '') AS Value FROM Photos ORDER BY ItemId")).ShouldBe(["Paris/beach.jpg|X100|2024-07-14 10:00:00", "notes.pdf||"]);
        (await QueryAsync("SELECT p.RelativePath || ' ' || t.Text AS Value FROM FileTags g JOIN Photos p ON p.ItemId = g.ItemId JOIN Terms t ON t.Id = g.TermId ORDER BY p.ItemId, t.Text"))
            .ShouldBe(["Paris/beach.jpg beach", "Paris/beach.jpg paris", "notes.pdf paper"]);
        (await QueryAsync("SELECT Name || '|' || Kind || '|' || Category AS Value FROM FileSearch ORDER BY ItemId")).ShouldBe(["beach.jpg|Image|Place", "notes.pdf|Other|Scene"]);
        (await QueryAsync("SELECT Term || Sent AS Value FROM PhotoTags UNION ALL SELECT Name FROM PersonTags")).ShouldBe(["beach1", "Anna"]);
        (await QueryAsync("SELECT \"table\" AS Value FROM pragma_foreign_key_check")).ShouldBeEmpty();
    }

    // One change for each trigger.
    private async Task ShouldFollowEveryChangeAsync()
    {
        var search = "SELECT Name || '|' || Category AS Value FROM FileSearch ORDER BY ItemId";
        await RunAsync("UPDATE Photos SET RelativePath = 'Paris/sea.jpg' WHERE RelativePath = 'Paris/beach.jpg'");
        (await QueryAsync(search)).ShouldBe(["sea.jpg|Place", "notes.pdf|Scene"]);
        await using (var context = temporary.Database.CreateContext()) await TemporaryPhotoDatabase.TagBeforeUpgradeAsync(context, Notes, "Document", "tax");
        (await QueryAsync(search)).ShouldBe(["sea.jpg|Place", "notes.pdf|Document"]);
        await RunAsync("DELETE FROM FileTags WHERE TermId = (SELECT Id FROM Terms WHERE Text = 'tax')");
        (await QueryAsync(search)).ShouldBe(["sea.jpg|Place", "notes.pdf|Scene"]);
        await temporary.SetStatusAsync("paris", AStarDev.PhotoAndFileManager.Classification.TermStatus.Ignored);
        (await QueryAsync(search)).ShouldBe(["sea.jpg|Scene", "notes.pdf|Scene"]);
        await RunAsync("UPDATE Categories SET Name = 'View' WHERE Name = 'Scene'");
        (await QueryAsync(search)).ShouldBe(["sea.jpg|View", "notes.pdf|View"]);
        await using (var context = temporary.Database.CreateContext()) await TemporaryPhotoDatabase.InsertBeforeUpgradeAsync(context, new Guid("0000000C-0000-4000-8000-000000000000"), "new.jpg", []);

        (await QueryAsync(search)).ShouldBe(["sea.jpg|View", "notes.pdf|View", "new.jpg|"]);
        await RunAsync("DELETE FROM Photos WHERE RelativePath = 'Paris/sea.jpg'");
        (await QueryAsync(search)).ShouldBe(["notes.pdf|View", "new.jpg|"]);
    }

    private async Task MigrateAsync(string? target)
    {
        await using var context = temporary.Database.CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(target, Token);
    }

    private Task<List<string>> ColumnsAsync() => QueryAsync("SELECT name AS Value FROM pragma_table_info('Photos') WHERE name IN ('TermIds', 'Categories', 'Places') ORDER BY name");

    private Task<List<string>> SchemaAsync(string type)
        => QueryAsync($"SELECT name || ' ' || ifnull(sql, '') AS Value FROM sqlite_master WHERE type = '{type}' ORDER BY name");

    private async Task<List<string>> QueryAsync(string sql)
    {
        await using var context = temporary.Database.CreateContext();

        return await context.Database.SqlQueryRaw<string>(sql).ToListAsync(Token);
    }

    private async Task RunAsync(string sql)
    {
        await using var context = temporary.Database.CreateContext();
        _ = await context.Database.ExecuteSqlRawAsync(sql, Token);
    }
}
