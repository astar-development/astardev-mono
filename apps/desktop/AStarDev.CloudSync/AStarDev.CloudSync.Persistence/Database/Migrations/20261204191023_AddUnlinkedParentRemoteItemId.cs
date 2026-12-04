using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <inheritdoc />
internal sealed partial class AddUnlinkedParentRemoteItemId : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "UnlinkedParentRemoteItemId",
            table: "Items",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Items_SyncJobId_UnlinkedParentRemoteItemId",
            table: "Items",
            columns: new[] { "SyncJobId", "UnlinkedParentRemoteItemId" },
            filter: "UnlinkedParentRemoteItemId IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Items_SyncJobId_UnlinkedParentRemoteItemId",
            table: "Items");

        // EF would rebuild Items to drop a column, losing its FileSearch triggers.
        migrationBuilder.Sql("ALTER TABLE Items DROP COLUMN UnlinkedParentRemoteItemId;");
    }
}
