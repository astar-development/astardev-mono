using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212170548_AddDateOverride : Migration
{
    // EF would rebuild the Photos table to change a generated column; SQLite can drop and add a virtual one in place once its index is gone.
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "DateOverride",
            table: "Photos",
            type: "TEXT",
            nullable: true);
        RecreateTimelineDate(migrationBuilder, "COALESCE(DateOverride, CASE WHEN DateTakenEstimated = 0 AND DateTaken >= '1990-01-01' THEN DateTaken END)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        RecreateTimelineDate(migrationBuilder, "CASE WHEN DateTakenEstimated = 0 THEN DateTaken END");
        migrationBuilder.Sql("ALTER TABLE Photos DROP COLUMN DateOverride;");
    }

    private static void RecreateTimelineDate(MigrationBuilder migrationBuilder, string sql)
    {
        migrationBuilder.Sql("DROP INDEX IX_Photos_TimelineDate_ItemId;");
        migrationBuilder.Sql("ALTER TABLE Photos DROP COLUMN TimelineDate;");
        migrationBuilder.Sql($"ALTER TABLE Photos ADD COLUMN TimelineDate TEXT GENERATED ALWAYS AS ({sql}) VIRTUAL;");
        migrationBuilder.Sql("CREATE INDEX IX_Photos_TimelineDate_ItemId ON Photos (TimelineDate DESC, ItemId);");
    }
}
