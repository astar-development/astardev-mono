using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212194847_AddPlaceTags : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "TaggedCountry",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TaggedTown",
            table: "Photos",
            type: "TEXT",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "TaggedCountry",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "TaggedTown",
            table: "Photos");
    }
}
