using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212034238_AddDuplicateDecisions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DuplicateDecisions",
            columns: table => new
            {
                SetKey = table.Column<string>(type: "TEXT", nullable: false),
                KeeperPath = table.Column<string>(type: "TEXT", nullable: true),
                NotDuplicates = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DuplicateDecisions", x => x.SetKey);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DuplicateDecisions");
    }
}
