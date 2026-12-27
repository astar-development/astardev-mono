using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212223808_AddPhotoQuality : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<float>(
            name: "BrightShare",
            table: "Photos",
            type: "REAL",
            nullable: true);

        migrationBuilder.AddColumn<float>(
            name: "DarkShare",
            table: "Photos",
            type: "REAL",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "QualityFailure",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "QualityState",
            table: "Photos",
            type: "TEXT",
            nullable: false,
            defaultValue: "Pending");

        migrationBuilder.AddColumn<int>(
            name: "QualityVersion",
            table: "Photos",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.AddColumn<double>(
            name: "Sharpness",
            table: "Photos",
            type: "REAL",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Photos_QualityState_QualityVersion",
            table: "Photos",
            columns: new[] { "QualityState", "QualityVersion" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Photos_QualityState_QualityVersion",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "BrightShare",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "DarkShare",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "QualityFailure",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "QualityState",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "QualityVersion",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "Sharpness",
            table: "Photos");
    }
}
