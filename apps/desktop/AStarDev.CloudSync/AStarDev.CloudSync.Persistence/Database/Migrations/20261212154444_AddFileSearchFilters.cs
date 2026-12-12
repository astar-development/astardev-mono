using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <inheritdoc />
internal sealed partial class AddFileSearchFilters : Migration
{
    private static readonly string[] itemTriggers = ["FileSearch_ItemAdded", "FileSearch_ItemChanged", "FileSearch_SnapshotAdded", "FileSearch_SnapshotChanged", "FileSearch_SnapshotRemoved"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "AccountId",
            table: "FileSearch",
            type: "TEXT",
            nullable: false,
            defaultValue: Guid.Empty);

        migrationBuilder.AddColumn<string>(
            name: "Extension",
            table: "FileSearch",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<long>(
            name: "ModifiedUtc",
            table: "FileSearch",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0L);

        DropItemTriggers(migrationBuilder);
        CreateItemTriggers(migrationBuilder);
        migrationBuilder.Sql($"UPDATE FileSearch SET AccountId = (SELECT j.AccountId FROM Items i JOIN SyncJobs j ON j.Id = i.SyncJobId WHERE i.Id = FileSearch.ItemId), ModifiedUtc = {ModifiedOf("FileSearch.ItemId")}, Extension = {ExtensionOf("Name")}");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        DropItemTriggers(migrationBuilder);

        // DropColumn rebuilds the table, which the category triggers that write FileSearch forbid; SQLite drops an unindexed column in place.
        foreach (var column in new[] { "AccountId", "Extension", "ModifiedUtc" }) migrationBuilder.Sql($"ALTER TABLE FileSearch DROP COLUMN {column}");

        AddFileSearch.CreateItemTriggers(migrationBuilder);
    }

    private static void DropItemTriggers(MigrationBuilder migrationBuilder)
    {
        foreach (var trigger in itemTriggers) migrationBuilder.Sql($"DROP TRIGGER {trigger}");
    }

    // The same rule as the size: the local time when the local size is known, otherwise the provider's, otherwise 0 ticks.
    internal static string ModifiedOf(string itemId)
        => $"coalesce((SELECT ModifiedUtc FROM ItemSnapshots WHERE ItemId = {itemId} AND SnapshotSource = 'Local' AND Size >= 0), (SELECT ModifiedUtc FROM ItemSnapshots WHERE ItemId = {itemId} AND SnapshotSource = 'Remote'), 0)";

    // rtrim with every character but the dot strips back to the last dot. lower() folds ASCII only, which covers file extensions.
    internal static string ExtensionOf(string name) => $"(CASE WHEN instr({name}, '.') > 0 THEN lower(substr({name}, length(rtrim({name}, replace({name}, '.', ''))) + 1)) ELSE '' END)";

    private static void CreateItemTriggers(MigrationBuilder migrationBuilder)
    {
        CreateFileTriggers(migrationBuilder, Add());
        foreach (var (trigger, change, row) in new[] { ("Added", "INSERT", "NEW"), ("Changed", "UPDATE OF Size, ModifiedUtc", "NEW"), ("Removed", "DELETE", "OLD") })
            migrationBuilder.Sql($"CREATE TRIGGER FileSearch_Snapshot{trigger} AFTER {change} ON ItemSnapshots BEGIN UPDATE FileSearch SET Size = {AddFileSearch.SizeOf($"{row}.ItemId")}, ModifiedUtc = {ModifiedOf($"{row}.ItemId")} WHERE ItemId = {row}.ItemId; END");
    }

    /// <summary>Creates the triggers that add a file's row when its item is added and rebuild it when its path or type changes, using <paramref name="add"/>.</summary>
    internal static void CreateFileTriggers(MigrationBuilder migrationBuilder, string add)
    {
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_ItemAdded AFTER INSERT ON Items BEGIN {add} END");
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_ItemChanged AFTER UPDATE OF LocalPath, ItemType ON Items WHEN OLD.LocalPath <> NEW.LocalPath OR OLD.ItemType <> NEW.ItemType BEGIN DELETE FROM FileSearch WHERE ItemId = NEW.Id; {add} {AddFileSearch.Refresh("NEW.Id")} END");
    }

    /// <summary>The insert <see cref="CreateFileTriggers"/> runs, adding any further columns and their values, each list starting with a comma.</summary>
    internal static string Add(string moreColumns = "", string moreValues = "")
    {
        var name = AddFileSearch.NameOf("NEW.LocalPath");

        return $"INSERT INTO FileSearch (ItemId, Name, Size, Uncategorised, Category, AccountId, ModifiedUtc, Extension{moreColumns}) "
            + $"SELECT NEW.Id, {name}, {AddFileSearch.SizeOf("NEW.Id")}, 1, '', (SELECT AccountId FROM SyncJobs WHERE Id = NEW.SyncJobId), {ModifiedOf("NEW.Id")}, {ExtensionOf(name)}{moreValues} WHERE NEW.ItemType = 'File';";
    }
}
