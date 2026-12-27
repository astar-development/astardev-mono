using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212224958_AddVideos : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<double>(
            name: "DurationSeconds",
            table: "Photos",
            type: "REAL",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "IsVideo",
            table: "Photos",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "VideoCodec",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Photos_IsVideo_MetadataState",
            table: "Photos",
            columns: new[] { "IsVideo", "MetadataState" });

        // Videos are listed from now on: one full listing brings in those CloudSync already has.
        migrationBuilder.Sql("UPDATE SyncState SET ChangeCursor = NULL, RunChangeCursor = NULL, RunSinceChange = NULL, RunAfterItemId = NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Photos_IsVideo_MetadataState",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "DurationSeconds",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "IsVideo",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "VideoCodec",
            table: "Photos");
    }
}
