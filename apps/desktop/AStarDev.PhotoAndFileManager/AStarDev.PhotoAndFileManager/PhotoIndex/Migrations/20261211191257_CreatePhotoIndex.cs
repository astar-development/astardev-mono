using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261211191257_CreatePhotoIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Photos",
            columns: table => new
            {
                ItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                AccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                AccountName = table.Column<string>(type: "TEXT", nullable: false),
                RelativePath = table.Column<string>(type: "TEXT", nullable: false),
                LocalPath = table.Column<string>(type: "TEXT", nullable: true),
                Size = table.Column<long>(type: "INTEGER", nullable: false),
                LocalHash = table.Column<string>(type: "TEXT", nullable: true),
                ModifiedUtc = table.Column<long>(type: "INTEGER", nullable: false),
                FirstSeenUtc = table.Column<long>(type: "INTEGER", nullable: false),
                TermIds = table.Column<string>(type: "TEXT", nullable: false),
                ListedInRun = table.Column<long>(type: "INTEGER", nullable: false),
                DateTaken = table.Column<DateTime>(type: "TEXT", nullable: true),
                DateTakenOffsetMinutes = table.Column<int>(type: "INTEGER", nullable: true),
                DateTakenEstimated = table.Column<bool>(type: "INTEGER", nullable: true),
                Width = table.Column<int>(type: "INTEGER", nullable: true),
                Height = table.Column<int>(type: "INTEGER", nullable: true),
                Orientation = table.Column<int>(type: "INTEGER", nullable: true),
                CameraMake = table.Column<string>(type: "TEXT", nullable: true),
                CameraModel = table.Column<string>(type: "TEXT", nullable: true),
                Latitude = table.Column<double>(type: "REAL", nullable: true),
                Longitude = table.Column<double>(type: "REAL", nullable: true),
                SubSecondTime = table.Column<string>(type: "TEXT", nullable: true),
                BurstId = table.Column<string>(type: "TEXT", nullable: true),
                DHash = table.Column<long>(type: "INTEGER", nullable: true),
                PHash = table.Column<long>(type: "INTEGER", nullable: true),
                HashVersion = table.Column<int>(type: "INTEGER", nullable: true),
                MetadataState = table.Column<string>(type: "TEXT", nullable: false),
                MetadataFailure = table.Column<string>(type: "TEXT", nullable: true),
                PerceptualHashState = table.Column<string>(type: "TEXT", nullable: false),
                PerceptualHashFailure = table.Column<string>(type: "TEXT", nullable: true),
                Favourite = table.Column<bool>(type: "INTEGER", nullable: false),
                LastShownUtc = table.Column<long>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Photos", x => x.ItemId);
            });

        migrationBuilder.CreateTable(
            name: "Settings",
            columns: table => new
            {
                Key = table.Column<string>(type: "TEXT", nullable: false),
                Value = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Settings", x => x.Key);
            });

        migrationBuilder.CreateTable(
            name: "SyncState",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false),
                ChangeCursor = table.Column<long>(type: "INTEGER", nullable: true),
                RunChangeCursor = table.Column<long>(type: "INTEGER", nullable: true),
                RunSinceChange = table.Column<long>(type: "INTEGER", nullable: true),
                RunAfterItemId = table.Column<Guid>(type: "TEXT", nullable: true),
                RunNumber = table.Column<long>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SyncState", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Photos_ListedInRun",
            table: "Photos",
            column: "ListedInRun");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Photos");

        migrationBuilder.DropTable(
            name: "Settings");

        migrationBuilder.DropTable(
            name: "SyncState");
    }
}
