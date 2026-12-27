using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261227144516_DropClassificationColumns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Plain SQL, because EF rebuilds the table to drop a column, which drops the triggers that keep FileSearch and can delete every row that refers to a photo.
        migrationBuilder.Sql("ALTER TABLE Photos DROP COLUMN TermIds");
        migrationBuilder.Sql("ALTER TABLE Photos DROP COLUMN Categories");
        migrationBuilder.Sql("ALTER TABLE Photos DROP COLUMN Places");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Categories",
            table: "Photos",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<string>(
            name: "Places",
            table: "Photos",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<string>(
            name: "TermIds",
            table: "Photos",
            type: "TEXT",
            nullable: false,
            defaultValue: "[]");

        // An older version reads the columns; forgetting the cursor makes its next sync list every file again, which fills them.
        migrationBuilder.Sql("UPDATE SyncState SET ChangeCursor = NULL, RunChangeCursor = NULL, RunSinceChange = NULL, RunAfterItemId = NULL");
    }
}
