using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <summary>
/// Sends every face of an unnamed, unignored person with no face the user placed back to be grouped again, and removes those people, so faces the old
/// single-link grouping chained into one person are grouped afresh on the next run. Named and ignored people and people with placed faces keep their faces.
/// </summary>
public partial class _20261218201651_RegroupUnnamedPeople : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE "Faces" SET "PersonId" = NULL, "Grouped" = 0
            WHERE "NotAPerson" = 0
              AND "PersonId" IS NOT NULL
              AND "PersonId" NOT IN (SELECT "Id" FROM "People" WHERE "Name" IS NOT NULL OR "Ignored" = 1)
              AND "PersonId" NOT IN (SELECT "PersonId" FROM "Faces" WHERE "Pinned" = 1 AND "PersonId" IS NOT NULL);
            """);
        migrationBuilder.Sql("""
            DELETE FROM "People"
            WHERE "Name" IS NULL AND "Ignored" = 0 AND "Id" NOT IN (SELECT "PersonId" FROM "Faces" WHERE "PersonId" IS NOT NULL);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The old groups are gone; grouping makes new ones either way.
    }
}
