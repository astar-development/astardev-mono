using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261211202913_AddPerceptualHashIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_Photos_PerceptualHashState_HashVersion",
            table: "Photos",
            columns: new[] { "PerceptualHashState", "HashVersion" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Photos_PerceptualHashState_HashVersion",
            table: "Photos");
    }
}
