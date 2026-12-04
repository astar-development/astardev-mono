using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <inheritdoc />
internal sealed partial class AddDuplicateHashIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_ItemSnapshots_Size_Hash",
            table: "ItemSnapshots",
            columns: new[] { "Size", "Hash" },
            filter: "SnapshotSource = 'Local' AND Hash IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ItemSnapshots_Size_Hash",
            table: "ItemSnapshots");
    }
}
