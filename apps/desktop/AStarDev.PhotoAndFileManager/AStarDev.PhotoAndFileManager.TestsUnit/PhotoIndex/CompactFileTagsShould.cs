using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

/// <summary>Moves tags from text ids to integer keys and back, and gives every file and term a key of its own.</summary>
public sealed class CompactFileTagsShould : IDisposable
{
    private const string Before = "20261227144516_DropClassificationColumns";
    private const string Search = "SELECT Name || '|' || Category || '|' || Uncategorised AS Value FROM FileSearch ORDER BY ItemId";

    private static readonly Guid Beach = new("0000000A-0000-4000-8000-000000000000");
    private static readonly Guid Notes = new("0000000B-0000-4000-8000-000000000000");
    private static readonly Guid Plain = new("0000000C-0000-4000-8000-000000000000");
    private static readonly string[] Tags = ["Paris/beach.jpg|Place|paris|User", "Paris/beach.jpg|Scene|beach|Automatic", "notes.pdf|Scene|beach|User", "notes.pdf|Scene|paper|Automatic"];

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task keep_every_tag_with_its_file_term_and_origin()
    {
        await SeedOldAsync();
        var before = await QueryAsync("SELECT ItemId || TermId || Origin AS Value FROM FileTags ORDER BY ItemId, TermId");
        var search = await QueryAsync(Search);

        _ = await temporary.MigratedAsync();

        (await QueryAsync("SELECT p.ItemId || t.Id || g.Origin AS Value FROM FileTags g JOIN Photos p ON p.FileKey = g.FileKey JOIN Terms t ON t.TermKey = g.TermKey ORDER BY p.ItemId, t.Id")).ShouldBe(before);
        (await TagsAsync()).ShouldBe(Tags);
        (await QueryAsync(Search)).ShouldBe(search);
        (await QueryAsync("SELECT sql AS Value FROM sqlite_master WHERE name = 'FileTags'")).ShouldHaveSingleItem().TrimEnd().ShouldEndWith("WITHOUT ROWID");
        (await QueryAsync("SELECT name AS Value FROM sqlite_master WHERE name LIKE '%Old%' OR sql LIKE '%OldFileTags%'")).ShouldBeEmpty();
        (await QueryAsync("SELECT \"table\" AS Value FROM pragma_foreign_key_check")).ShouldBeEmpty();
    }

    [Fact]
    public async Task keep_search_in_step_with_every_later_change()
    {
        await SeedOldAsync();
        _ = await temporary.MigratedAsync();
        (await QueryAsync(Search)).ShouldBe(["beach.jpg|Place|0", "notes.pdf|Scene|0", "plain.txt||1"]);

        await temporary.TagAsync(Notes, ("Document", "tax"));
        (await QueryAsync(Search)).ShouldBe(["beach.jpg|Place|0", "notes.pdf|Document|0", "plain.txt||1"]);
        await RunAsync("DELETE FROM FileTags WHERE TermKey = (SELECT TermKey FROM Terms WHERE Text = 'tax')");
        (await QueryAsync(Search)).ShouldBe(["beach.jpg|Place|0", "notes.pdf|Scene|0", "plain.txt||1"]);
        await temporary.SetStatusAsync("paris", TermStatus.Ignored);
        (await QueryAsync(Search)).ShouldBe(["beach.jpg|Scene|0", "notes.pdf|Scene|0", "plain.txt||1"]);
        await RunAsync("UPDATE Terms SET CategoryId = (SELECT Id FROM Categories WHERE Name = 'Document') WHERE Text = 'paper'");
        (await QueryAsync(Search)).ShouldBe(["beach.jpg|Scene|0", "notes.pdf|Document|0", "plain.txt||1"]);
        await RunAsync("UPDATE Categories SET Name = 'View' WHERE Name = 'Scene'");
        (await QueryAsync(Search)).ShouldBe(["beach.jpg|View|0", "notes.pdf|Document|0", "plain.txt||1"]);
        await RunAsync("UPDATE Photos SET RelativePath = 'Paris/sea.jpg' WHERE RelativePath = 'Paris/beach.jpg'");
        (await QueryAsync(Search)).ShouldBe(["sea.jpg|View|0", "notes.pdf|Document|0", "plain.txt||1"]);
        await RunAsync("DELETE FROM Photos WHERE RelativePath = 'Paris/sea.jpg'");
        (await QueryAsync(Search)).ShouldBe(["notes.pdf|Document|0", "plain.txt||1"]);
        (await TagsAsync()).ShouldBe(["notes.pdf|Document|paper|Automatic", "notes.pdf|View|beach|User"]);
    }

    [Theory]
    [InlineData("INSERT INTO FileTags SELECT '0000000F-0000-4000-8000-000000000000', Id, 'User' FROM Terms WHERE Text = 'beach'")]
    [InlineData("INSERT INTO FileTags SELECT ItemId, '0000000F-0000-4000-8000-000000000000', 'User' FROM Photos WHERE RelativePath = 'plain.txt'")]
    public async Task refuse_to_lose_a_tag_without_a_file_or_term_and_leave_the_database_as_it_was(string orphan)
    {
        await SeedOldAsync();
        await RunAsync($"PRAGMA foreign_keys = OFF; {orphan}; PRAGMA foreign_keys = ON;");
        var before = await EverythingAsync();

        (await temporary.Database.MigrateAsync(Token)).ShouldBeOfType<Fail<Unit, string>>().Error.ShouldContain("some tags belong to no file or term");

        (await EverythingAsync()).ShouldBe(before);
        await RunAsync("DELETE FROM FileTags WHERE '0000000F-0000-4000-8000-000000000000' IN (ItemId, TermId)");
        _ = await temporary.MigratedAsync();
        (await TagsAsync()).ShouldBe(Tags);
    }

    [Fact]
    public async Task undo_everything_when_it_stops_after_the_old_table_is_dropped()
    {
        await SeedOldAsync();
        // The migration creates a trigger with this name near its end.
        await RunAsync("CREATE TRIGGER Terms_TermKey AFTER INSERT ON Terms BEGIN SELECT 1; END");
        var before = await EverythingAsync();

        (await temporary.Database.MigrateAsync(Token)).ShouldBeOfType<Fail<Unit, string>>().Error.ShouldContain("Terms_TermKey");

        (await EverythingAsync()).ShouldBe(before);
        await RunAsync("DROP TRIGGER Terms_TermKey");
        _ = await temporary.MigratedAsync();
        (await TagsAsync()).ShouldBe(Tags);
    }

    [Fact]
    public async Task run_again_after_the_app_was_killed_during_a_migration()
    {
        await SeedOldAsync();
        // What a killed migration leaves: its changes are undone, but its lock was committed before them.
        await RunAsync("INSERT INTO __EFMigrationsLock (Id, Timestamp) VALUES (1, '2026-12-27 12:00:00')");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(TimeSpan.FromSeconds(30));

        (await temporary.Database.MigrateAsync(stop.Token)).ShouldBeOfType<Ok<Unit, string>>();

        (await TagsAsync()).ShouldBe(Tags);
    }

    [Fact]
    public async Task wait_while_another_process_migrates()
    {
        await SeedOldAsync();
        Task<Result<Unit, string>> migrating;
        await using (new FileStream(temporary.Database.Path + ".migrating", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            migrating = temporary.Database.MigrateAsync(Token);
            await Task.Delay(TimeSpan.FromSeconds(1), Token);
            migrating.IsCompleted.ShouldBeFalse();
        }

        (await migrating).ShouldBeOfType<Ok<Unit, string>>();
        (await TagsAsync()).ShouldBe(Tags);
    }

    [Fact]
    public async Task put_the_old_layout_back_on_a_downgrade_with_the_tags_of_now()
    {
        await SeedOldAsync();
        var schema = await SchemaAsync();
        var before = await QueryAsync("SELECT ItemId || TermId || Origin AS Value FROM FileTags ORDER BY ItemId, TermId");
        _ = await temporary.MigratedAsync();
        await temporary.TagAsync(Plain, ("Scene", "beach"));

        await MigrateAsync(Before);

        (await SchemaAsync()).ShouldBe(schema);
        (await QueryAsync($"SELECT ItemId || TermId || Origin AS Value FROM FileTags WHERE ItemId <> '{Plain.ToString().ToUpperInvariant()}' ORDER BY ItemId, TermId")).ShouldBe(before);
        (await QueryAsync(Search)).ShouldBe(["beach.jpg|Place|0", "notes.pdf|Scene|0", "plain.txt|Scene|0"]);
        await RunAsync("DELETE FROM FileTags WHERE Origin = 'User'");
        (await QueryAsync(Search)).ShouldBe(["beach.jpg|Scene|0", "notes.pdf|Scene|0", "plain.txt||1"]);
        await MigrateAsync(null);
        (await TagsAsync()).ShouldBe(["Paris/beach.jpg|Scene|beach|Automatic", "notes.pdf|Scene|paper|Automatic"]);
    }

    [Fact]
    public async Task keep_tags_on_the_right_files_and_terms_after_a_vacuum()
    {
        await SeedOldAsync();
        _ = await temporary.MigratedAsync();
        await RunAsync($"DELETE FROM Photos WHERE ItemId = '{Beach.ToString().ToUpperInvariant()}'");
        await RunAsync("DELETE FROM Terms WHERE Text = 'paris'");
        // SQLite allows VACUUM to number the rows again, though this version does not, so the test does it too.
        await RunAsync("UPDATE Photos SET rowid = 100 - rowid");
        await RunAsync("UPDATE Terms SET rowid = 100 - rowid");

        await RunAsync("VACUUM");

        (await TagsAsync()).ShouldBe(Tags[2..]);
        await temporary.TagAsync(Plain, ("Scene", "sand"));
        (await TagsAsync()).ShouldBe([.. Tags[2..], "plain.txt|Scene|sand|User"]);
    }

    [Fact]
    public async Task give_every_new_file_and_term_a_key_nothing_else_has_or_had_tags_under()
    {
        await SeedOldAsync();
        _ = await temporary.MigratedAsync();
        await using (var context = temporary.Database.CreateContext())
        {
            var files = new[] { new Photo { ItemId = Guid.NewGuid(), RelativePath = "one.jpg" }, new Photo { ItemId = Guid.NewGuid(), RelativePath = "two.jpg" } };
            context.Photos.AddRange(files);
            _ = await context.SaveChangesAsync(Token);
            var stored = await context.Photos.AsNoTracking().ToDictionaryAsync(photo => photo.ItemId, photo => photo.FileKey, Token);
            files.ShouldAllBe(file => file.FileKey > 0 && file.FileKey == stored[file.ItemId]);

            // Several rows of one statement, one of them ignored because its category has it.
            await TemporaryPhotoDatabase.InsertBeforeUpgradeAsync(context, Guid.NewGuid(), "three.jpg", []);
            _ = await context.Database.ExecuteSqlRawAsync("INSERT OR IGNORE INTO Terms (Id, Text, CategoryId, Source, Status) SELECT value, value, Categories.Id, 'Seed', 'Active' FROM json_each('[\"x\", \"y\", \"beach\"]'), Categories", Token);
        }

        (await QueryAsync("SELECT RelativePath AS Value FROM Photos WHERE FileKey < 1 OR FileKey IN (SELECT FileKey FROM Photos GROUP BY FileKey HAVING count(*) > 1)")).ShouldBeEmpty();
        (await QueryAsync("SELECT Text AS Value FROM Terms WHERE TermKey < 1 OR TermKey IN (SELECT TermKey FROM Terms GROUP BY TermKey HAVING count(*) > 1)")).ShouldBeEmpty();
        (await QueryAsync("SELECT p.RelativePath AS Value FROM Photos p LEFT JOIN FileSearch s ON s.ItemId = p.ItemId AND s.FileKey = p.FileKey WHERE s.ItemId IS NULL")).ShouldBeEmpty();

        // A tag left without its file, as another program could do with foreign keys off, must not go to the next file.
        var newest = Guid.NewGuid();
        await using (var context = temporary.Database.CreateContext()) await TemporaryPhotoDatabase.InsertBeforeUpgradeAsync(context, newest, "newest.jpg", []);
        await temporary.TagAsync(newest, ("Scene", "sand"));
        await RunAsync("PRAGMA foreign_keys = OFF; DELETE FROM Photos WHERE RelativePath = 'newest.jpg'; PRAGMA foreign_keys = ON;");
        await using (var context = temporary.Database.CreateContext()) await TemporaryPhotoDatabase.InsertBeforeUpgradeAsync(context, Guid.NewGuid(), "next.jpg", []);
        (await TagsAsync()).ShouldBe(Tags);
    }

    [Fact]
    public async Task match_the_model()
    {
        await using var context = (await temporary.MigratedAsync()).CreateContext();

        context.Database.HasPendingModelChanges().ShouldBeFalse();
        (await QueryAsync("SELECT 'on' AS Value FROM pragma_foreign_keys WHERE foreign_keys = 1")).ShouldBe(["on"]);
    }

    public void Dispose() => temporary.Dispose();

    private async Task SeedOldAsync()
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(temporary.Database.Path)!);
        await MigrateAsync(Before);
        await using var context = temporary.Database.CreateContext();
        await TemporaryPhotoDatabase.InsertBeforeUpgradeAsync(context, Beach, "Paris/beach.jpg", []);
        await TemporaryPhotoDatabase.InsertBeforeUpgradeAsync(context, Notes, "notes.pdf", new() { ["Kind"] = "Other" });
        await TemporaryPhotoDatabase.InsertBeforeUpgradeAsync(context, Plain, "plain.txt", new() { ["Kind"] = "Other" });
        await TemporaryPhotoDatabase.TagBeforeUpgradeAsync(context, Beach, "Place", "paris");
        await TemporaryPhotoDatabase.TagBeforeUpgradeAsync(context, Beach, "Scene", "beach", TagOrigin.Automatic);
        await TemporaryPhotoDatabase.TagBeforeUpgradeAsync(context, Notes, "Scene", "beach");
        await TemporaryPhotoDatabase.TagBeforeUpgradeAsync(context, Notes, "Scene", "paper", TagOrigin.Automatic);
    }

    private Task<List<string>> TagsAsync() => QueryAsync("""
        SELECT p.RelativePath || '|' || c.Name || '|' || t.Text || '|' || g.Origin AS Value
        FROM FileTags g JOIN Photos p ON p.FileKey = g.FileKey JOIN Terms t ON t.TermKey = g.TermKey JOIN Categories c ON c.Id = t.CategoryId ORDER BY p.ItemId, c.Name, t.Text
        """);

    // The schema and every row the migration touches, in the old layout.
    private async Task<List<string>> EverythingAsync() =>
    [
        .. await SchemaAsync(),
        .. await QueryAsync("SELECT 'tag ' || ItemId || TermId || Origin AS Value FROM FileTags ORDER BY 1"),
        .. await QueryAsync("SELECT 'file ' || rowid || ItemId || RelativePath AS Value FROM Photos ORDER BY 1"),
        .. await QueryAsync("SELECT 'term ' || rowid || Id || Text || Status AS Value FROM Terms ORDER BY 1"),
        .. await QueryAsync("SELECT 'search ' || ItemId || Category || Uncategorised AS Value FROM FileSearch ORDER BY 1"),
        .. await QueryAsync("SELECT MigrationId AS Value FROM __EFMigrationsHistory ORDER BY 1")
    ];

    // Line breaks aside: SQLite keeps the text of a table whose column is dropped again, but not its layout.
    private async Task<List<string>> SchemaAsync()
        => (await QueryAsync("SELECT type || ' ' || name || ' ' || ifnull(sql, '') AS Value FROM sqlite_master WHERE name NOT LIKE '%EFMigrations%' ORDER BY type, name")).ConvertAll(sql => string.Join(' ', sql.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    private async Task MigrateAsync(string? target)
    {
        await using var context = temporary.Database.CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(target, Token);
    }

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
