using AStarDev.CloudSync.Ports;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <inheritdoc />
internal sealed partial class MarkItemsOnDisk : Migration
{
    internal static readonly string[] columns = ["SyncJobId", "IsOnDisk"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsOnDisk",
            table: "Items",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.Sql($"UPDATE Items SET IsOnDisk = EXISTS (SELECT 1 FROM ItemSnapshots WHERE ItemSnapshots.ItemId = Items.Id AND ItemSnapshots.SnapshotSource = 'Local' AND ItemSnapshots.Size <> {ILocalObservationStore.DeletedSize});");

        migrationBuilder.CreateIndex(
            name: "IX_Items_SyncJobId_IsOnDisk",
            table: "Items",
            columns: columns);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Items_SyncJobId_IsOnDisk",
            table: "Items");

        migrationBuilder.DropColumn(
            name: "IsOnDisk",
            table: "Items");
    }
}
