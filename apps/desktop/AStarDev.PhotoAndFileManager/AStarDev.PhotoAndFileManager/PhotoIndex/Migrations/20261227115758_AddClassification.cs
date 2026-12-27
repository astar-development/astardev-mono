using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261227115758_AddClassification : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "ClassificationPending",
            table: "Photos",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "Categories",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Categories", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Terms",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Text = table.Column<string>(type: "TEXT", nullable: false),
                CategoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                Source = table.Column<string>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Terms", x => x.Id);
                table.ForeignKey(
                    name: "FK_Terms_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "FileTags",
            columns: table => new
            {
                ItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                TermId = table.Column<Guid>(type: "TEXT", nullable: false),
                Origin = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FileTags", x => new { x.ItemId, x.TermId });
                table.ForeignKey(
                    name: "FK_FileTags_Photos_ItemId",
                    column: x => x.ItemId,
                    principalTable: "Photos",
                    principalColumn: "ItemId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_FileTags_Terms_TermId",
                    column: x => x.TermId,
                    principalTable: "Terms",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Photos_ClassificationPending",
            table: "Photos",
            column: "ItemId",
            filter: "ClassificationPending");

        migrationBuilder.CreateIndex(
            name: "IX_Categories_Name",
            table: "Categories",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileTags_TermId_ItemId",
            table: "FileTags",
            columns: new[] { "TermId", "ItemId" });

        migrationBuilder.CreateIndex(
            name: "IX_Terms_CategoryId_Text",
            table: "Terms",
            columns: new[] { "CategoryId", "Text" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FileTags");

        migrationBuilder.DropTable(
            name: "Terms");

        migrationBuilder.DropTable(
            name: "Categories");

        migrationBuilder.DropIndex(
            name: "IX_Photos_ClassificationPending",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "ClassificationPending",
            table: "Photos");
    }
}
