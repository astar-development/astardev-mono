using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212212639_AddPhotoTags : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "TagVocabulary",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "PhotoTags",
            columns: table => new
            {
                ItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                Category = table.Column<string>(type: "TEXT", nullable: false),
                Term = table.Column<string>(type: "TEXT", nullable: false),
                Score = table.Column<float>(type: "REAL", nullable: false),
                Review = table.Column<string>(type: "TEXT", nullable: true),
                Sent = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PhotoTags", x => new { x.ItemId, x.Category, x.Term });
                table.ForeignKey(
                    name: "FK_PhotoTags_Photos_ItemId",
                    column: x => x.ItemId,
                    principalTable: "Photos",
                    principalColumn: "ItemId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Photos_ClipState_TagVocabulary",
            table: "Photos",
            columns: new[] { "ClipState", "TagVocabulary" });

        migrationBuilder.CreateIndex(
            name: "IX_PhotoTags_Score",
            table: "PhotoTags",
            column: "Score");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PhotoTags");

        migrationBuilder.DropIndex(
            name: "IX_Photos_ClipState_TagVocabulary",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "TagVocabulary",
            table: "Photos");
    }
}
