using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.WallhavenScraper.Database.Migrations;

/// <summary>
/// Adds the day each search category was last scraped. A category with progress (images or a last page) is taken as scraped today, the day this runs,
/// so a run later the same day skips it; a category never scraped stays empty.
/// </summary>
public partial class _20261207193436_AddLastScraped : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "LastScraped",
            table: "SearchCategories",
            type: "TEXT",
            nullable: true);

        // EF Core stores DateOnly in SQLite as yyyy-MM-dd text, the shape date() returns.
        migrationBuilder.Sql("UPDATE SearchCategories SET LastScraped = date('now', 'localtime') WHERE LastKnownImageCount > 0 OR LastPageVisited > 0;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LastScraped",
            table: "SearchCategories");
    }
}
