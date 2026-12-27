using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261213010813_AddAlbums : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AlbumItems",
            columns: table => new
            {
                AlbumId = table.Column<long>(type: "INTEGER", nullable: false),
                ItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                Excluded = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AlbumItems", x => new { x.AlbumId, x.ItemId });
            });

        migrationBuilder.CreateTable(
            name: "Albums",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Rules = table.Column<string>(type: "TEXT", nullable: false),
                CachedCount = table.Column<int>(type: "INTEGER", nullable: false),
                CountStamp = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Albums", x => x.Id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AlbumItems");

        migrationBuilder.DropTable(
            name: "Albums");
    }
}
