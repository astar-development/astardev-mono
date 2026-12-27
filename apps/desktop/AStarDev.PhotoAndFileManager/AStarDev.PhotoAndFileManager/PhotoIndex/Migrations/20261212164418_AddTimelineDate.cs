using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212164418_AddTimelineDate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "TimelineDate",
            table: "Photos",
            type: "TEXT",
            nullable: true,
            computedColumnSql: "CASE WHEN DateTakenEstimated = 0 THEN DateTaken END",
            stored: false);

        migrationBuilder.CreateIndex(
            name: "IX_Photos_TimelineDate_ItemId",
            table: "Photos",
            columns: new[] { "TimelineDate", "ItemId" },
            descending: new[] { true, false });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Photos_TimelineDate_ItemId",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "TimelineDate",
            table: "Photos");
    }
}
