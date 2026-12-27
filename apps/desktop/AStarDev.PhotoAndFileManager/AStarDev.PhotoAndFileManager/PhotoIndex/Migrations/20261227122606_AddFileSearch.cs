using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261227122606_AddFileSearch : Migration
{
    private const string TagsWithCategory = "FROM FileTags g JOIN Terms t ON t.Id = g.TermId AND t.Status = 'Active' JOIN Categories c ON c.Id = t.CategoryId WHERE g.ItemId = FileSearch.ItemId";

    // Works out the category again for the rows matched by the condition that follows.
    private const string Recategorise = $"UPDATE FileSearch SET (Category, Uncategorised) = (SELECT ifnull(min(c.Name), ''), min(c.Name) IS NULL {TagsWithCategory}) WHERE ";

    private static readonly string[] triggers = ["FileSearch_FileAdded", "FileSearch_FileChanged", "FileSearch_TagAdded", "FileSearch_TagRemoved", "FileSearch_TermChanged", "FileSearch_CategoryRenamed"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FileSearch",
            columns: table => new
            {
                ItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                Path = table.Column<string>(type: "TEXT", nullable: false),
                Extension = table.Column<string>(type: "TEXT", nullable: false),
                Kind = table.Column<string>(type: "TEXT", nullable: false),
                Size = table.Column<long>(type: "INTEGER", nullable: false),
                AccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                ModifiedUtc = table.Column<long>(type: "INTEGER", nullable: false),
                FirstSeenUtc = table.Column<long>(type: "INTEGER", nullable: false),
                DateTaken = table.Column<DateTime>(type: "TEXT", nullable: true),
                Uncategorised = table.Column<bool>(type: "INTEGER", nullable: false),
                Category = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FileSearch", x => x.ItemId);
                table.ForeignKey(
                    name: "FK_FileSearch_Photos_ItemId",
                    column: x => x.ItemId,
                    principalTable: "Photos",
                    principalColumn: "ItemId",
                    onDelete: ReferentialAction.Cascade);
            });

        // A later migration that rebuilds Photos, FileTags, Terms or Categories, as EF does to drop a column, drops that table's triggers, so it must create them again.
        CreateFileTriggers(migrationBuilder);
        CreateCategoryTriggers(migrationBuilder);
        migrationBuilder.Sql($"{Insert("Photos")} FROM Photos;");
        migrationBuilder.Sql($"{Recategorise}ItemId IN (SELECT ItemId FROM FileTags);");

        // Indexed after the rows are filled in, which is much faster than keeping the indexes row by row.
        migrationBuilder.CreateIndex(
            name: "IX_FileSearch_AccountId_Kind",
            table: "FileSearch",
            columns: new[] { "AccountId", "Kind" });

        migrationBuilder.CreateIndex(
            name: "IX_FileSearch_Category",
            table: "FileSearch",
            columns: new[] { "Uncategorised", "Category", "Name", "ItemId", "Kind" });

        migrationBuilder.CreateIndex(
            name: "IX_FileSearch_CategoryDescending",
            table: "FileSearch",
            columns: new[] { "Uncategorised", "Category", "Name", "ItemId", "Kind" },
            descending: new[] { false, true, true, true, false });

        migrationBuilder.CreateIndex(
            name: "IX_FileSearch_ModifiedUtc_ItemId_Kind",
            table: "FileSearch",
            columns: new[] { "ModifiedUtc", "ItemId", "Kind" });

        migrationBuilder.CreateIndex(
            name: "IX_FileSearch_Name_ItemId_Kind",
            table: "FileSearch",
            columns: new[] { "Name", "ItemId", "Kind" });

        migrationBuilder.CreateIndex(
            name: "IX_FileSearch_Size_ItemId_Kind",
            table: "FileSearch",
            columns: new[] { "Size", "ItemId", "Kind" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var trigger in triggers) migrationBuilder.Sql($"DROP TRIGGER {trigger};");

        migrationBuilder.DropTable(
            name: "FileSearch");
    }

    private static string NameOf(string path) => $"substr({path}, length(rtrim({path}, replace({path}, '/', ''))) + 1)";

    // lower() folds ASCII only, which covers file extensions.
    private static string ExtensionOf(string name) => $"(CASE WHEN instr({name}, '.') > 0 THEN lower(substr({name}, length(rtrim({name}, replace({name}, '.', ''))) + 1)) ELSE '' END)";

    internal static string Insert(string row)
    {
        var name = NameOf($"{row}.RelativePath");

        return "INSERT INTO FileSearch (ItemId, Name, Path, Extension, Kind, Size, AccountId, ModifiedUtc, FirstSeenUtc, DateTaken, Uncategorised, Category) "
            + $"SELECT {row}.ItemId, {name}, {row}.RelativePath, {ExtensionOf(name)}, {row}.Kind, {row}.Size, {row}.AccountId, {row}.ModifiedUtc, {row}.FirstSeenUtc, {row}.DateTaken, 1, ''";
    }

    internal static void CreateFileTriggers(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_FileAdded AFTER INSERT ON Photos BEGIN {Insert("NEW")}; END;");
        var name = NameOf("NEW.RelativePath");
        migrationBuilder.Sql($"""
            CREATE TRIGGER FileSearch_FileChanged AFTER UPDATE OF RelativePath, Kind, Size, AccountId, ModifiedUtc, FirstSeenUtc, DateTaken ON Photos
            BEGIN
                UPDATE FileSearch SET Name = {name}, Path = NEW.RelativePath, Extension = {ExtensionOf(name)}, Kind = NEW.Kind, Size = NEW.Size, AccountId = NEW.AccountId, ModifiedUtc = NEW.ModifiedUtc,
                    FirstSeenUtc = NEW.FirstSeenUtc, DateTaken = NEW.DateTaken WHERE ItemId = NEW.ItemId;
            END;
            """);
    }

    internal static void CreateCategoryTriggers(MigrationBuilder migrationBuilder)
    {
        // Classification adds millions of tags, so an added tag is compared with the category held, not worked out from every tag of the file.
        migrationBuilder.Sql("""
            CREATE TRIGGER FileSearch_TagAdded AFTER INSERT ON FileTags
            BEGIN
                UPDATE FileSearch SET Category = added.Name, Uncategorised = 0
                FROM (SELECT c.Name FROM Terms t JOIN Categories c ON c.Id = t.CategoryId WHERE t.Id = NEW.TermId AND t.Status = 'Active') AS added
                WHERE ItemId = NEW.ItemId AND (Uncategorised OR added.Name < Category COLLATE NOCASE);
            END;
            """);
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_TagRemoved AFTER DELETE ON FileTags BEGIN {Recategorise}ItemId = OLD.ItemId; END;");
        migrationBuilder.Sql($"""
            CREATE TRIGGER FileSearch_TermChanged AFTER UPDATE OF Status, CategoryId ON Terms WHEN OLD.Status <> NEW.Status OR OLD.CategoryId <> NEW.CategoryId
            BEGIN {Recategorise}ItemId IN (SELECT ItemId FROM FileTags WHERE TermId = NEW.Id); END;
            """);
        migrationBuilder.Sql($"""
            CREATE TRIGGER FileSearch_CategoryRenamed AFTER UPDATE OF Name ON Categories WHEN OLD.Name <> NEW.Name COLLATE BINARY
            BEGIN {Recategorise}ItemId IN (SELECT g.ItemId FROM FileTags g JOIN Terms t ON t.Id = g.TermId WHERE t.CategoryId = NEW.Id); END;
            """);
    }
}
