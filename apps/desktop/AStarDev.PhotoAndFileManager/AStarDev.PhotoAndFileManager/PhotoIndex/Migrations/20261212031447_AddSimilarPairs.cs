using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212031447_AddSimilarPairs : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "PairsFound",
            table: "Photos",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "SimilarPairs",
            columns: table => new
            {
                FirstItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                SecondItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                Distance = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SimilarPairs", x => new { x.FirstItemId, x.SecondItemId });
            });

        migrationBuilder.CreateIndex(
            name: "IX_Photos_PairsFound",
            table: "Photos",
            column: "PairsFound");

        migrationBuilder.CreateIndex(
            name: "IX_SimilarPairs_SecondItemId",
            table: "SimilarPairs",
            column: "SecondItemId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "SimilarPairs");

        migrationBuilder.DropIndex(
            name: "IX_Photos_PairsFound",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "PairsFound",
            table: "Photos");
    }
}
