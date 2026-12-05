using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.WallhavenScraper.Database.Migrations;

/// <inheritdoc />
internal sealed partial class AddScrapeModes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // A saved settings row ran Categories only before modes existed, so it keeps doing so.
        migrationBuilder.AddColumn<bool>(
            name: "RunCategories",
            table: "Settings",
            type: "INTEGER",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<bool>(
            name: "RunHot",
            table: "Settings",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "RunTop",
            table: "Settings",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "RunCategories",
            table: "Settings");

        migrationBuilder.DropColumn(
            name: "RunHot",
            table: "Settings");

        migrationBuilder.DropColumn(
            name: "RunTop",
            table: "Settings");
    }
}
