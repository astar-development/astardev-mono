using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.CloudSync.Persistence.Migrations;

/// <inheritdoc />
internal sealed partial class AddOperationAgeIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_Operations_CreatedUtc",
            table: "Operations",
            column: "CreatedUtc");

        migrationBuilder.Sql("CREATE INDEX IX_Operations_FinishedOrCreatedUtc ON Operations (COALESCE(FinishedUtc, CreatedUtc) DESC, Priority);");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX IX_Operations_FinishedOrCreatedUtc;");

        migrationBuilder.DropIndex(
            name: "IX_Operations_CreatedUtc",
            table: "Operations");
    }
}
