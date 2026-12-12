using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <inheritdoc />
internal sealed partial class AddFileSearch : Migration
{
    private const string Columns = "INSERT INTO FileSearch (ItemId, Name, Size, Uncategorised, Category)";

    private const string MarkUncategorised = "UPDATE FileSearch SET Uncategorised = (Category = '') WHERE ";

    private static readonly string[] triggers = ["FileSearch_ItemAdded", "FileSearch_ItemChanged", "FileSearch_SnapshotAdded", "FileSearch_SnapshotChanged", "FileSearch_SnapshotRemoved", "FileSearch_LinkAdded", "FileSearch_LinkRemoved", "FileSearch_TermChanged", "FileSearch_CategoryRenamed"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FileSearch",
            columns: table => new
            {
                ItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                Size = table.Column<long>(type: "INTEGER", nullable: false),
                Uncategorised = table.Column<bool>(type: "INTEGER", nullable: false),
                Category = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FileSearch", x => x.ItemId);
                table.ForeignKey(
                    name: "FK_FileSearch_Items_ItemId",
                    column: x => x.ItemId,
                    principalTable: "Items",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        // A later migration that rebuilds Items, ItemSnapshots, FileLinks, Terms or Categories drops that table's triggers, so it must create them again.
        CreateItemTriggers(migrationBuilder);
        CreateCategoryTriggers(migrationBuilder);
        migrationBuilder.Sql($"{Columns} SELECT Id, Name, Size, Category = '', Category FROM (SELECT Id, {NameOf("LocalPath")} AS Name, {SizeOf("Items.Id")} AS Size, {CategoryOf("Items.Id")} AS Category FROM Items WHERE ItemType = 'File')");

        // Indexed after the backfill, which is much faster than maintaining the indexes row by row.
        migrationBuilder.CreateIndex(
            name: "IX_FileSearch_Category",
            table: "FileSearch",
            columns: ["Uncategorised", "Category", "Name", "ItemId", "Size"]);

        migrationBuilder.CreateIndex(
            name: "IX_FileSearch_CategoryDescending",
            table: "FileSearch",
            columns: ["Uncategorised", "Category", "Name", "ItemId", "Size"],
            descending: [false, true, true, true, false]);

        migrationBuilder.CreateIndex(
            name: "IX_FileSearch_Name_ItemId_Size",
            table: "FileSearch",
            columns: ["Name", "ItemId", "Size"]);

        migrationBuilder.CreateIndex(
            name: "IX_FileSearch_Size_ItemId_Name",
            table: "FileSearch",
            columns: ["Size", "ItemId", "Name"]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var trigger in triggers) migrationBuilder.Sql($"DROP TRIGGER {trigger}");

        migrationBuilder.DropTable(
            name: "FileSearch");
    }

    /// <summary>The last segment of a path.</summary>
    internal static string NameOf(string path) => $"substr({path}, length(rtrim({path}, replace({path}, '/', ''))) + 1)";

    /// <summary>The size on disk, otherwise at the provider, otherwise -1.</summary>
    internal static string SizeOf(string itemId) => $"coalesce((SELECT Size FROM ItemSnapshots WHERE ItemId = {itemId} AND SnapshotSource = 'Local' AND Size >= 0), (SELECT Size FROM ItemSnapshots WHERE ItemId = {itemId} AND SnapshotSource = 'Remote'), -1)";

    private static string CategoryOf(string itemId) => $"ifnull((SELECT c.Name FROM FileLinks l JOIN Terms t ON t.Id = l.TermId AND t.Status = 'Active' JOIN Categories c ON c.Id = t.CategoryId WHERE l.ItemId = {itemId} ORDER BY c.Name COLLATE NOCASE LIMIT 1), '')";

    /// <summary>Refills the category of the rows matched by the condition that follows. <see cref="MarkUncategorised"/> runs after it, from the new category.</summary>
    private static string Recategorise => $"UPDATE FileSearch SET Category = {CategoryOf("FileSearch.ItemId")} WHERE ";

    /// <summary>Refills the category of one file.</summary>
    internal static string Refresh(string itemId) => $"{Recategorise}ItemId = {itemId}; {MarkUncategorised}ItemId = {itemId};";

    /// <summary>Creates the item and snapshot triggers as this migration made them.</summary>
    internal static void CreateItemTriggers(MigrationBuilder migrationBuilder)
    {
        var add = $"{Columns} SELECT NEW.Id, {NameOf("NEW.LocalPath")}, {SizeOf("NEW.Id")}, 1, '' WHERE NEW.ItemType = 'File';";
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_ItemAdded AFTER INSERT ON Items BEGIN {add} END");
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_ItemChanged AFTER UPDATE OF LocalPath, ItemType ON Items WHEN OLD.LocalPath <> NEW.LocalPath OR OLD.ItemType <> NEW.ItemType BEGIN DELETE FROM FileSearch WHERE ItemId = NEW.Id; {add} {Refresh("NEW.Id")} END");
        foreach (var (name, change, row) in new[] { ("Added", "INSERT", "NEW"), ("Changed", "UPDATE OF Size", "NEW"), ("Removed", "DELETE", "OLD") })
            migrationBuilder.Sql($"CREATE TRIGGER FileSearch_Snapshot{name} AFTER {change} ON ItemSnapshots BEGIN UPDATE FileSearch SET Size = {SizeOf($"{row}.ItemId")} WHERE ItemId = {row}.ItemId; END");
    }

    private static void CreateCategoryTriggers(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_LinkAdded AFTER INSERT ON FileLinks BEGIN {Refresh("NEW.ItemId")} END");
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_LinkRemoved AFTER DELETE ON FileLinks BEGIN {Refresh("OLD.ItemId")} END");
        const string OfTerm = "ItemId IN (SELECT ItemId FROM FileLinks WHERE TermId = NEW.Id)";
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_TermChanged AFTER UPDATE OF Status, CategoryId ON Terms WHEN OLD.Status <> NEW.Status OR OLD.CategoryId <> NEW.CategoryId BEGIN {Recategorise}{OfTerm}; {MarkUncategorised}{OfTerm}; END");
        const string OfCategory = "ItemId IN (SELECT l.ItemId FROM FileLinks l JOIN Terms t ON t.Id = l.TermId WHERE t.CategoryId = NEW.Id)";
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_CategoryRenamed AFTER UPDATE OF Name ON Categories WHEN OLD.Name <> NEW.Name COLLATE BINARY BEGIN {Recategorise}{OfCategory}; END");
    }
}
