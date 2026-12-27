using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212060652_AddPhotoMarks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Favourite",
            table: "Photos");

        migrationBuilder.CreateTable(
            name: "PhotoMarks",
            columns: table => new
            {
                ItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                Favourite = table.Column<bool>(type: "INTEGER", nullable: false),
                NeverShow = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PhotoMarks", x => x.ItemId);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PhotoMarks");

        migrationBuilder.AddColumn<bool>(
            name: "Favourite",
            table: "Photos",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);
    }
}
