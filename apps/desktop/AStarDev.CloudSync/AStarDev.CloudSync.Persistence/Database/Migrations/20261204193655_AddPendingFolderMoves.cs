using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <inheritdoc />
internal sealed partial class AddPendingFolderMoves : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PendingFolderMoves",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                SyncJobId = table.Column<Guid>(type: "TEXT", nullable: false),
                FromPath = table.Column<string>(type: "TEXT", nullable: false),
                ToPath = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PendingFolderMoves", x => x.Id);
                table.ForeignKey(
                    name: "FK_PendingFolderMoves_SyncJobs_SyncJobId",
                    column: x => x.SyncJobId,
                    principalTable: "SyncJobs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PendingFolderMoves_SyncJobId",
            table: "PendingFolderMoves",
            column: "SyncJobId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PendingFolderMoves");
    }
}
