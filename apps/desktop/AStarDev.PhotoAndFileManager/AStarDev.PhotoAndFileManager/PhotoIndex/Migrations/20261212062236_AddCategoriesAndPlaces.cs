using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212062236_AddCategoriesAndPlaces : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Categories",
            table: "Photos",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<string>(
            name: "Places",
            table: "Photos",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]");

        // Photos already indexed have no categories or places yet; forgetting the cursor makes the next sync list every file again.
        migrationBuilder.Sql("UPDATE SyncState SET ChangeCursor = NULL, RunChangeCursor = NULL, RunSinceChange = NULL, RunAfterItemId = NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Categories",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "Places",
            table: "Photos");
    }
}
