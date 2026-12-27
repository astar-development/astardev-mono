using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <summary>
/// Stores each tag as two small numbers instead of two text ids, which makes the table about a tenth of its size.
/// Plain SQL throughout: EF rebuilds Photos and Terms to add a unique constraint, which drops their triggers, and it cannot make a table WITHOUT ROWID.
/// </summary>
public partial class _20261227211055_CompactFileTags : Migration
{
    private const string TagsWithCategory = "FROM FileTags g JOIN Terms t ON t.TermKey = g.TermKey AND t.Status = 'Active' JOIN Categories c ON c.Id = t.CategoryId WHERE g.FileKey = FileSearch.FileKey";

    // Works out the category again for the rows matched by the condition that follows.
    private const string Recategorise = $"UPDATE FileSearch SET (Category, Uncategorised) = (SELECT ifnull(min(c.Name), ''), min(c.Name) IS NULL {TagsWithCategory}) WHERE ";

    // Every trigger that reads or writes FileTags, and the one that adds the search row, which needs the file's key.
    private static readonly string[] searchTriggers = ["FileSearch_FileAdded", "FileSearch_TagAdded", "FileSearch_TagRemoved", "FileSearch_TermChanged", "FileSearch_CategoryRenamed"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        DropTriggers(migrationBuilder, searchTriggers);

        // The row ids only give the first numbers; from here on the columns hold them, because VACUUM can change a row id.
        migrationBuilder.Sql("ALTER TABLE Photos ADD COLUMN FileKey INTEGER NOT NULL DEFAULT 0");
        migrationBuilder.Sql("UPDATE Photos SET FileKey = rowid");
        migrationBuilder.Sql("CREATE UNIQUE INDEX AK_Photos_FileKey ON Photos (FileKey)");
        migrationBuilder.Sql("ALTER TABLE Terms ADD COLUMN TermKey INTEGER NOT NULL DEFAULT 0");
        migrationBuilder.Sql("UPDATE Terms SET TermKey = rowid");
        migrationBuilder.Sql("CREATE UNIQUE INDEX AK_Terms_TermKey ON Terms (TermKey)");
        migrationBuilder.Sql("ALTER TABLE FileSearch ADD COLUMN FileKey INTEGER NOT NULL DEFAULT 0");
        migrationBuilder.Sql("UPDATE FileSearch SET FileKey = (SELECT FileKey FROM Photos WHERE Photos.ItemId = FileSearch.ItemId)");
        migrationBuilder.Sql("CREATE INDEX IX_FileSearch_FileKey ON FileSearch (FileKey)");

        migrationBuilder.Sql("ALTER TABLE FileTags RENAME TO OldFileTags");
        migrationBuilder.Sql("""
            CREATE TABLE FileTags (
                FileKey INTEGER NOT NULL,
                TermKey INTEGER NOT NULL,
                Origin TEXT NOT NULL,
                CONSTRAINT PK_FileTags PRIMARY KEY (FileKey, TermKey),
                CONSTRAINT FK_FileTags_Photos_FileKey FOREIGN KEY (FileKey) REFERENCES Photos (FileKey) ON DELETE CASCADE,
                CONSTRAINT FK_FileTags_Terms_TermKey FOREIGN KEY (TermKey) REFERENCES Terms (TermKey) ON DELETE CASCADE
            ) WITHOUT ROWID
            """);
        // In key order, which fills the pages.
        migrationBuilder.Sql("""
            INSERT INTO FileTags (FileKey, TermKey, Origin)
            SELECT p.FileKey, t.TermKey, g.Origin FROM OldFileTags g JOIN Photos p ON p.ItemId = g.ItemId JOIN Terms t ON t.Id = g.TermId ORDER BY p.FileKey, t.TermKey
            """);
        RequireEveryTag(migrationBuilder);
        migrationBuilder.Sql("DROP TABLE OldFileTags");
        migrationBuilder.Sql("CREATE INDEX IX_FileTags_TermKey_FileKey ON FileTags (TermKey, FileKey)");

        CreateKeyTriggers(migrationBuilder);
        CreateSearchTriggers(migrationBuilder);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        DropTriggers(migrationBuilder, [.. searchTriggers, "FileSearch_FileChanged", "Photos_FileKey", "Terms_TermKey"]);

        migrationBuilder.Sql("ALTER TABLE FileTags RENAME TO OldFileTags");
        migrationBuilder.Sql("""
            CREATE TABLE "FileTags" (
                "ItemId" TEXT NOT NULL,
                "TermId" TEXT NOT NULL,
                "Origin" TEXT NOT NULL,
                CONSTRAINT "PK_FileTags" PRIMARY KEY ("ItemId", "TermId"),
                CONSTRAINT "FK_FileTags_Photos_ItemId" FOREIGN KEY ("ItemId") REFERENCES "Photos" ("ItemId") ON DELETE CASCADE,
                CONSTRAINT "FK_FileTags_Terms_TermId" FOREIGN KEY ("TermId") REFERENCES "Terms" ("Id") ON DELETE CASCADE
            )
            """);
        migrationBuilder.Sql("""
            INSERT INTO FileTags (ItemId, TermId, Origin)
            SELECT p.ItemId, t.Id, g.Origin FROM OldFileTags g JOIN Photos p ON p.FileKey = g.FileKey JOIN Terms t ON t.TermKey = g.TermKey ORDER BY p.ItemId, t.Id
            """);
        RequireEveryTag(migrationBuilder);
        migrationBuilder.Sql("DROP TABLE OldFileTags");
        migrationBuilder.Sql("""CREATE INDEX "IX_FileTags_TermId_ItemId" ON "FileTags" ("TermId", "ItemId")""");

        migrationBuilder.Sql("DROP INDEX IX_FileSearch_FileKey");
        migrationBuilder.Sql("ALTER TABLE FileSearch DROP COLUMN FileKey");
        migrationBuilder.Sql("DROP INDEX AK_Terms_TermKey");
        migrationBuilder.Sql("ALTER TABLE Terms DROP COLUMN TermKey");
        migrationBuilder.Sql("DROP INDEX AK_Photos_FileKey");
        migrationBuilder.Sql("ALTER TABLE Photos DROP COLUMN FileKey");

        _20261227122606_AddFileSearch.CreateFileTriggers(migrationBuilder);
        _20261227122606_AddFileSearch.CreateCategoryTriggers(migrationBuilder);
    }

    private static void DropTriggers(MigrationBuilder migrationBuilder, string[] names)
    {
        foreach (var name in names) migrationBuilder.Sql($"DROP TRIGGER {name}");
    }

    // The join leaves out a tag whose file or term is missing. Failing here undoes the whole migration, so the old tags stay; the constraint's name is the message the user sees.
    private static void RequireEveryTag(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("CREATE TEMP TABLE TagsLeftBehind (Tags INTEGER CONSTRAINT \"some tags belong to no file or term, so no tag was changed; see docs/runbooks/photomanager-database.md\" CHECK (Tags = 0))");
        migrationBuilder.Sql("INSERT INTO TagsLeftBehind SELECT (SELECT count(*) FROM OldFileTags) - (SELECT count(*) FROM FileTags)");
        migrationBuilder.Sql("DROP TABLE TagsLeftBehind");
    }

    // One above every key in use, by a tag too, so a new file or term never takes over tags left by an old one. Always set, whatever the INSERT gave.
    private static void CreateKeyTriggers(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TRIGGER Photos_FileKey AFTER INSERT ON Photos
            BEGIN
                UPDATE Photos SET FileKey = 1 + max((SELECT max(FileKey) FROM Photos), ifnull((SELECT max(FileKey) FROM FileTags), 0)) WHERE ItemId = NEW.ItemId;
            END
            """);
        migrationBuilder.Sql("""
            CREATE TRIGGER Terms_TermKey AFTER INSERT ON Terms
            BEGIN
                UPDATE Terms SET TermKey = 1 + max((SELECT max(TermKey) FROM Terms), ifnull((SELECT max(TermKey) FROM FileTags), 0)) WHERE Id = NEW.Id;
            END
            """);
    }

    // The triggers of AddFileSearch, reading tags by key.
    private static void CreateSearchTriggers(MigrationBuilder migrationBuilder)
    {
        // SQLite does not say which of two triggers on one event runs first, so the search row waits for the key and not for the new file.
        migrationBuilder.Sql($"""
            CREATE TRIGGER FileSearch_FileAdded AFTER UPDATE OF FileKey ON Photos
            BEGIN
                {_20261227122606_AddFileSearch.Insert("NEW")};
                UPDATE FileSearch SET FileKey = NEW.FileKey WHERE ItemId = NEW.ItemId;
            END
            """);
        // Classification adds millions of tags, so an added tag is compared with the category held, not worked out from every tag of the file.
        migrationBuilder.Sql("""
            CREATE TRIGGER FileSearch_TagAdded AFTER INSERT ON FileTags
            BEGIN
                UPDATE FileSearch SET Category = added.Name, Uncategorised = 0
                FROM (SELECT c.Name FROM Terms t JOIN Categories c ON c.Id = t.CategoryId WHERE t.TermKey = NEW.TermKey AND t.Status = 'Active') AS added
                WHERE FileKey = NEW.FileKey AND (Uncategorised OR added.Name < Category COLLATE NOCASE);
            END
            """);
        migrationBuilder.Sql($"CREATE TRIGGER FileSearch_TagRemoved AFTER DELETE ON FileTags BEGIN {Recategorise}FileKey = OLD.FileKey; END");
        migrationBuilder.Sql($"""
            CREATE TRIGGER FileSearch_TermChanged AFTER UPDATE OF Status, CategoryId ON Terms WHEN OLD.Status <> NEW.Status OR OLD.CategoryId <> NEW.CategoryId
            BEGIN {Recategorise}FileKey IN (SELECT FileKey FROM FileTags WHERE TermKey = NEW.TermKey); END
            """);
        migrationBuilder.Sql($"""
            CREATE TRIGGER FileSearch_CategoryRenamed AFTER UPDATE OF Name ON Categories WHEN OLD.Name <> NEW.Name COLLATE BINARY
            BEGIN {Recategorise}FileKey IN (SELECT g.FileKey FROM FileTags g JOIN Terms t ON t.TermKey = g.TermKey WHERE t.CategoryId = NEW.Id); END
            """);
    }
}
