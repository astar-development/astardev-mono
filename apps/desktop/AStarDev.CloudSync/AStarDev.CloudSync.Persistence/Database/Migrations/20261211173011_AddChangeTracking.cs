using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <inheritdoc />
internal sealed partial class AddChangeTracking : Migration
{
    private const string Bump = "UPDATE ChangeCounter SET Value = Value + 1 WHERE Id = 1;";

    private const string Current = "(SELECT Value FROM ChangeCounter WHERE Id = 1)";

    // The database's clock as UTC ticks, used only to prune removed items after 30 days.
    private const string Now = "(CAST((julianday('now') - 2440587.5) * 86400000 AS INTEGER) * 10000 + 621355968000000000)";

    private static readonly string[] triggers =
        ["Changes_ItemAdded", "Changes_ItemChanged", "Changes_ItemRemoved", "Changes_SnapshotAdded", "Changes_SnapshotChanged", "Changes_SnapshotRemoved", "Changes_LinkAdded", "Changes_LinkRemoved", "Changes_TermChanged"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // A plain ADD COLUMN: no table rebuild, so the FileSearch triggers on Items stay.
        migrationBuilder.AddColumn<long>(
            name: "ChangeNumber",
            table: "Items",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.CreateTable(
            name: "RemovedItems",
            columns: table => new
            {
                ItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                RemovedUtc = table.Column<long>(type: "INTEGER", nullable: false),
                ChangeNumber = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RemovedItems", x => x.ItemId);
            });

        // One row: the last change number issued, and the highest one pruning has forgotten; a cursor below that floor needs a full resync.
        migrationBuilder.Sql("CREATE TABLE ChangeCounter (Id INTEGER NOT NULL PRIMARY KEY CHECK (Id = 1), Value INTEGER NOT NULL, PruneFloor INTEGER NOT NULL)");
        migrationBuilder.Sql("INSERT INTO ChangeCounter (Id, Value, PruneFloor) VALUES (1, 0, 0)");

        // Triggers number every change inside the write that makes it, including raw-SQL writes and cascades from accounts, jobs and terms.
        // A later migration that rebuilds Items, ItemSnapshots, FileLinks or Terms drops that table's triggers, so it must create them again.
        migrationBuilder.Sql($"CREATE TRIGGER Changes_ItemAdded AFTER INSERT ON Items BEGIN {Stamp("NEW.Id")} END");
        migrationBuilder.Sql("CREATE TRIGGER Changes_ItemChanged AFTER UPDATE OF LocalPath, IsOnDisk, ItemType, SyncJobId ON Items "
            + $"WHEN OLD.LocalPath <> NEW.LocalPath OR OLD.IsOnDisk <> NEW.IsOnDisk OR OLD.ItemType <> NEW.ItemType OR OLD.SyncJobId <> NEW.SyncJobId BEGIN {Stamp("NEW.Id")} END");
        migrationBuilder.Sql($"CREATE TRIGGER Changes_ItemRemoved AFTER DELETE ON Items BEGIN {Bump} INSERT OR REPLACE INTO RemovedItems (ItemId, RemovedUtc, ChangeNumber) VALUES (OLD.Id, {Now}, {Current}); END");
        migrationBuilder.Sql($"CREATE TRIGGER Changes_SnapshotAdded AFTER INSERT ON ItemSnapshots BEGIN {Stamp("NEW.ItemId")} END");
        migrationBuilder.Sql("CREATE TRIGGER Changes_SnapshotChanged AFTER UPDATE OF Size, Hash, ModifiedUtc ON ItemSnapshots "
            + $"WHEN OLD.Size IS NOT NEW.Size OR OLD.Hash IS NOT NEW.Hash OR OLD.ModifiedUtc IS NOT NEW.ModifiedUtc BEGIN {Stamp("NEW.ItemId")} END");
        migrationBuilder.Sql($"CREATE TRIGGER Changes_SnapshotRemoved AFTER DELETE ON ItemSnapshots BEGIN {Stamp("OLD.ItemId")} END");
        migrationBuilder.Sql($"CREATE TRIGGER Changes_LinkAdded AFTER INSERT ON FileLinks BEGIN {Stamp("NEW.ItemId")} END");
        migrationBuilder.Sql($"CREATE TRIGGER Changes_LinkRemoved AFTER DELETE ON FileLinks BEGIN {Stamp("OLD.ItemId")} END");
        migrationBuilder.Sql("CREATE TRIGGER Changes_TermChanged AFTER UPDATE OF Status ON Terms WHEN OLD.Status <> NEW.Status "
            + $"BEGIN {Bump} UPDATE Items SET ChangeNumber = {Current} WHERE Id IN (SELECT ItemId FROM FileLinks WHERE TermId = NEW.Id); END");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var trigger in triggers) migrationBuilder.Sql($"DROP TRIGGER {trigger}");

        migrationBuilder.Sql("DROP TABLE ChangeCounter");
        migrationBuilder.DropTable(
            name: "RemovedItems");

        // A plain DROP COLUMN, because EF's table rebuild would drop the FileSearch triggers on Items.
        migrationBuilder.Sql("ALTER TABLE Items DROP COLUMN ChangeNumber");
    }

    private static string Stamp(string itemId) => $"{Bump} UPDATE Items SET ChangeNumber = {Current} WHERE Id = {itemId};";
}
