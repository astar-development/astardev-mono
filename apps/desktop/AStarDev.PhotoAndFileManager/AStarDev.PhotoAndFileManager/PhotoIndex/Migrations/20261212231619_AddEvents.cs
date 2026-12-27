using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212231619_AddEvents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "EventChecked",
            table: "Photos",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "EventId",
            table: "Photos",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Events",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Start = table.Column<DateTime>(type: "TEXT", nullable: false),
                End = table.Column<DateTime>(type: "TEXT", nullable: false),
                PhotoCount = table.Column<int>(type: "INTEGER", nullable: false),
                Members = table.Column<int>(type: "INTEGER", nullable: false),
                Latitude = table.Column<double>(type: "REAL", nullable: true),
                Longitude = table.Column<double>(type: "REAL", nullable: true),
                CoverItemId = table.Column<Guid>(type: "TEXT", nullable: true),
                CoverChosen = table.Column<bool>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Events", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Photos_EventChecked",
            table: "Photos",
            column: "EventChecked");

        migrationBuilder.CreateIndex(
            name: "IX_Photos_EventId",
            table: "Photos",
            column: "EventId");

        migrationBuilder.CreateIndex(
            name: "IX_Events_Start",
            table: "Events",
            column: "Start");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Events");

        migrationBuilder.DropIndex(
            name: "IX_Photos_EventChecked",
            table: "Photos");

        migrationBuilder.DropIndex(
            name: "IX_Photos_EventId",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "EventChecked",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "EventId",
            table: "Photos");
    }
}
