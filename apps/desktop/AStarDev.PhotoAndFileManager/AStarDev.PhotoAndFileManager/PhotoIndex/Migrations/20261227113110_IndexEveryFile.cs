using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261227113110_IndexEveryFile : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Photos_EventId",
            table: "Photos");

        migrationBuilder.DropIndex(
            name: "IX_Photos_TimelineDate_ItemId",
            table: "Photos");

        migrationBuilder.AddColumn<string>(
            name: "Kind",
            table: "Photos",
            type: "TEXT",
            nullable: false,
            defaultValue: "Image");

        migrationBuilder.Sql("UPDATE Photos SET Kind = 'Video' WHERE IsVideo = 1");

        // Every file is listed from now on: one full listing brings in the other files CloudSync already has, and keeps what is known about each photo.
        migrationBuilder.Sql("UPDATE SyncState SET ChangeCursor = NULL, RunChangeCursor = NULL, RunSinceChange = NULL, RunAfterItemId = NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Photos_EventId_Kind",
            table: "Photos",
            columns: new[] { "EventId", "Kind" });

        migrationBuilder.CreateIndex(
            name: "IX_Photos_Kind",
            table: "Photos",
            column: "Kind");

        migrationBuilder.CreateIndex(
            name: "IX_Photos_TimelineDate_ItemId_Kind",
            table: "Photos",
            columns: new[] { "TimelineDate", "ItemId", "Kind" },
            descending: new[] { true, false, false });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // An older version would take them for photos.
        migrationBuilder.Sql("DELETE FROM Photos WHERE Kind = 'Other'");

        migrationBuilder.DropIndex(
            name: "IX_Photos_EventId_Kind",
            table: "Photos");

        migrationBuilder.DropIndex(
            name: "IX_Photos_Kind",
            table: "Photos");

        migrationBuilder.DropIndex(
            name: "IX_Photos_TimelineDate_ItemId_Kind",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "Kind",
            table: "Photos");

        migrationBuilder.CreateIndex(
            name: "IX_Photos_EventId",
            table: "Photos",
            column: "EventId");

        migrationBuilder.CreateIndex(
            name: "IX_Photos_TimelineDate_ItemId",
            table: "Photos",
            columns: new[] { "TimelineDate", "ItemId" },
            descending: new[] { true, false });
    }
}
