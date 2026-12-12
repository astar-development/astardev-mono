using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <inheritdoc />
internal sealed partial class AddFileSearchPath : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Path",
            table: "FileSearch",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        DropFileTriggers(migrationBuilder);
        AddFileSearchFilters.CreateFileTriggers(migrationBuilder, AddFileSearchFilters.Add(", Path", ", NEW.LocalPath"));
        migrationBuilder.Sql("UPDATE FileSearch SET Path = (SELECT LocalPath FROM Items WHERE Id = FileSearch.ItemId)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        DropFileTriggers(migrationBuilder);

        // DropColumn rebuilds the table, which the category triggers that write FileSearch forbid; SQLite drops an unindexed column in place.
        migrationBuilder.Sql("ALTER TABLE FileSearch DROP COLUMN Path");
        AddFileSearchFilters.CreateFileTriggers(migrationBuilder, AddFileSearchFilters.Add());
    }

    private static void DropFileTriggers(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TRIGGER FileSearch_ItemAdded");
        migrationBuilder.Sql("DROP TRIGGER FileSearch_ItemChanged");
    }
}
