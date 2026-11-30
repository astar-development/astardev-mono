using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <inheritdoc />
internal sealed partial class IndexKnownSnapshotsByJobAndPath : Migration
{
    internal static readonly string[] columns = ["SyncJobId", "Path"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_KnownSnapshots_SyncJobId_Path",
            table: "KnownSnapshots",
            columns: columns);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_KnownSnapshots_SyncJobId_Path",
            table: "KnownSnapshots");
    }
}
