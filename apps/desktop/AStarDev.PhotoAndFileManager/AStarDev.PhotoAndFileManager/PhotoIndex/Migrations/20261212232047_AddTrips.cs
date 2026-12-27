using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212232047_AddTrips : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "TripId",
            table: "Events",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Trips",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Start = table.Column<DateTime>(type: "TEXT", nullable: false),
                End = table.Column<DateTime>(type: "TEXT", nullable: false),
                Places = table.Column<string>(type: "TEXT", nullable: false),
                EventCount = table.Column<int>(type: "INTEGER", nullable: false),
                PhotoCount = table.Column<int>(type: "INTEGER", nullable: false),
                CoverItemId = table.Column<Guid>(type: "TEXT", nullable: true),
                Name = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Trips", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Events_TripId",
            table: "Events",
            column: "TripId");

        migrationBuilder.CreateIndex(
            name: "IX_Trips_Start",
            table: "Trips",
            column: "Start");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Trips");

        migrationBuilder.DropIndex(
            name: "IX_Events_TripId",
            table: "Events");

        migrationBuilder.DropColumn(
            name: "TripId",
            table: "Events");
    }
}
