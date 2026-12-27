using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212224324_AddScreenshots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "ScreenshotChecked",
            table: "Photos",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "ScreenshotRule",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Photos_ScreenshotChecked",
            table: "Photos",
            column: "ScreenshotChecked");

        migrationBuilder.CreateIndex(
            name: "IX_Photos_ScreenshotRule",
            table: "Photos",
            column: "ScreenshotRule");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Photos_ScreenshotChecked",
            table: "Photos");

        migrationBuilder.DropIndex(
            name: "IX_Photos_ScreenshotRule",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "ScreenshotChecked",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "ScreenshotRule",
            table: "Photos");
    }
}
