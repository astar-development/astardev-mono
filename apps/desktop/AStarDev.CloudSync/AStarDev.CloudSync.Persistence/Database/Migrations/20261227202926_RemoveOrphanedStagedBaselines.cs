using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <summary>Deletes the staged baselines whose operation is gone, and drops the job index that the <c>(SyncJobId, Path)</c> index makes redundant.</summary>
internal sealed partial class RemoveOrphanedStagedBaselines : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DELETE FROM StagedKnownSnapshots WHERE NOT EXISTS (SELECT 1 FROM Operations WHERE Operations.Id = StagedKnownSnapshots.OperationId)");
        migrationBuilder.DropIndex(
            name: "IX_KnownSnapshots_SyncJobId",
            table: "KnownSnapshots");
    }

    /// <inheritdoc />
    /// <remarks>The deleted baselines are not restored: no operation could have used them.</remarks>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_KnownSnapshots_SyncJobId",
            table: "KnownSnapshots",
            column: "SyncJobId");
    }
}
