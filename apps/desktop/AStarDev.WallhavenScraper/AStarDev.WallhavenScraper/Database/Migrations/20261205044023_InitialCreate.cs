using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.WallhavenScraper.Database.Migrations;

/// <inheritdoc />
internal sealed partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DownloadedWallpapers",
            columns: table => new
            {
                WallpaperId = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DownloadedWallpapers", x => x.WallpaperId);
            });

        migrationBuilder.CreateTable(
            name: "IgnoredWallpapers",
            columns: table => new
            {
                WallpaperId = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IgnoredWallpapers", x => x.WallpaperId);
            });

        migrationBuilder.CreateTable(
            name: "PendingTags",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                LocalPath = table.Column<string>(type: "TEXT", nullable: false),
                TagText = table.Column<string>(type: "TEXT", nullable: false),
                CategoryName = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PendingTags", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "PersonCategories",
            columns: table => new
            {
                Name = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PersonCategories", x => x.Name);
            });

        migrationBuilder.CreateTable(
            name: "SearchCategories",
            columns: table => new
            {
                TagId = table.Column<long>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                LastKnownImageCount = table.Column<int>(type: "INTEGER", nullable: false),
                LastPageVisited = table.Column<int>(type: "INTEGER", nullable: false),
                TotalPages = table.Column<int>(type: "INTEGER", nullable: false),
                IncludeInSearch = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SearchCategories", x => x.TagId);
            });

        migrationBuilder.CreateTable(
            name: "Settings",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false),
                BaseUrl = table.Column<string>(type: "TEXT", nullable: false),
                SearchStringPrefix = table.Column<string>(type: "TEXT", nullable: false),
                SearchStringSuffix = table.Column<string>(type: "TEXT", nullable: false),
                TopWallpapers = table.Column<string>(type: "TEXT", nullable: false),
                RootDirectory = table.Column<string>(type: "TEXT", nullable: false),
                BaseSaveDirectory = table.Column<string>(type: "TEXT", nullable: false),
                BaseDirectory = table.Column<string>(type: "TEXT", nullable: false),
                BaseDirectoryFamous = table.Column<string>(type: "TEXT", nullable: false),
                ApiKey = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Settings", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "TagFlags",
            columns: table => new
            {
                TagId = table.Column<long>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Category = table.Column<string>(type: "TEXT", nullable: false),
                Ignore = table.Column<bool>(type: "INTEGER", nullable: false),
                IsName = table.Column<bool>(type: "INTEGER", nullable: false),
                Famous = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TagFlags", x => x.TagId);
            });

        migrationBuilder.InsertData(
            table: "PersonCategories",
            column: "Name",
            values: new object[]
            {
                "Actress",
                "Celebrities",
                "Models",
                "Other Figures",
                "Pornstars"
            });

        migrationBuilder.CreateIndex(
            name: "IX_PendingTags_LocalPath",
            table: "PendingTags",
            column: "LocalPath");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DownloadedWallpapers");

        migrationBuilder.DropTable(
            name: "IgnoredWallpapers");

        migrationBuilder.DropTable(
            name: "PendingTags");

        migrationBuilder.DropTable(
            name: "PersonCategories");

        migrationBuilder.DropTable(
            name: "SearchCategories");

        migrationBuilder.DropTable(
            name: "Settings");

        migrationBuilder.DropTable(
            name: "TagFlags");
    }
}
