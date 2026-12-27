using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212192613_AddPlaceNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Country",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Region",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Town",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        // Photos read before place names were stored are read again, so the metadata worker names their places.
        migrationBuilder.Sql("UPDATE Photos SET MetadataState = 'Pending' WHERE Latitude IS NOT NULL AND MetadataState = 'Done';");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Country",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "Region",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "Town",
            table: "Photos");
    }
}
