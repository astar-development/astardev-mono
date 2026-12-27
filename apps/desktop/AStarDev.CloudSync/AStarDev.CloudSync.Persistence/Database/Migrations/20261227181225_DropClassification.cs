using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <summary>
/// Drops the classification triggers and search values, and leaves <c>FileSearch</c> with only what the file listing reads.
/// <c>Categories</c>, <c>Terms</c> and <c>FileLinks</c> stay with every row: they hold what the user made, and only the user deletes them, by hand.
/// Written in SQL because EF would rebuild <c>FileSearch</c> outside the migration's transaction, and its triggers on <c>Items</c> and <c>ItemSnapshots</c> forbid that.
/// </summary>
internal sealed partial class DropClassification : Migration
{
    // The triggers go first: SQLite refuses to rename a table while a trigger names one that is gone, and dropping the tags must not mark every file as changed.
    private static readonly string[] triggers =
    [
        "Changes_LinkAdded", "Changes_LinkRemoved", "Changes_TermChanged", "FileSearch_LinkAdded", "FileSearch_LinkRemoved", "FileSearch_TermChanged", "FileSearch_CategoryRenamed",
        "FileSearch_ItemAdded", "FileSearch_ItemChanged", "FileSearch_SnapshotAdded", "FileSearch_SnapshotChanged", "FileSearch_SnapshotRemoved"
    ];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var trigger in triggers) migrationBuilder.Sql($"DROP TRIGGER {trigger}");
        // Holds only the version of the shipped seed and when the last run finished, nothing the user made.
        migrationBuilder.Sql("DROP TABLE ClassificationState");
        migrationBuilder.Sql("DROP INDEX IX_ItemSnapshots_Size_Hash");
        migrationBuilder.Sql("DELETE FROM Settings WHERE Name IN ('search.thumbnails', 'search.thumbnail-size', 'duplicates.thumbnail-size')");

        migrationBuilder.Sql("""
            CREATE TABLE FileSearchKept (
                ItemId TEXT NOT NULL CONSTRAINT PK_FileSearch PRIMARY KEY,
                Name TEXT NOT NULL,
                Size INTEGER NOT NULL,
                CONSTRAINT FK_FileSearch_Items_ItemId FOREIGN KEY (ItemId) REFERENCES Items (Id) ON DELETE CASCADE)
            """);
        migrationBuilder.Sql("INSERT INTO FileSearchKept (ItemId, Name, Size) SELECT ItemId, Name, Size FROM FileSearch ORDER BY ItemId");
        migrationBuilder.Sql("DROP TABLE FileSearch");
        migrationBuilder.Sql("ALTER TABLE FileSearchKept RENAME TO FileSearch");

        // A later migration that rebuilds Items or ItemSnapshots drops that table's triggers, so it must create them again.
        // Rebuilding Items with foreign keys on would also delete every FileLinks row.
        var add = $"INSERT INTO FileSearch (ItemId, Name, Size) SELECT NEW.Id, {AddFileSearch.NameOf("NEW.LocalPath")}, {AddFileSearch.SizeOf("NEW.Id")} WHERE NEW.ItemType = 'File';";
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_ItemAdded AFTER INSERT ON Items BEGIN {add} END");
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_ItemChanged AFTER UPDATE OF LocalPath, ItemType ON Items WHEN OLD.LocalPath <> NEW.LocalPath OR OLD.ItemType <> NEW.ItemType BEGIN DELETE FROM FileSearch WHERE ItemId = NEW.Id; {add} END");
        foreach (var (name, change, row) in new[] { ("Added", "INSERT", "NEW"), ("Changed", "UPDATE OF Size", "NEW"), ("Removed", "DELETE", "OLD") })
            migrationBuilder.Sql($"CREATE TRIGGER FileSearch_Snapshot{name} AFTER {change} ON ItemSnapshots BEGIN UPDATE FileSearch SET Size = {AddFileSearch.SizeOf($"{row}.ItemId")} WHERE ItemId = {row}.ItemId; END");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
        => throw new NotSupportedException("The dropped search values and triggers cannot be brought back. Restore a copy of the database from before this migration instead.");
}
