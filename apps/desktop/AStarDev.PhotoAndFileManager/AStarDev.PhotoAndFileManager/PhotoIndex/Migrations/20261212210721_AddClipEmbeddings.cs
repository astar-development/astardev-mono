using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212210721_AddClipEmbeddings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ClipFailure",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ClipState",
            table: "Photos",
            type: "TEXT",
            nullable: false,
            defaultValue: "Pending");

        migrationBuilder.AddColumn<string>(
            name: "ClipVersion",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "PhotoEmbeddings",
            columns: table => new
            {
                ItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                Vector = table.Column<byte[]>(type: "BLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PhotoEmbeddings", x => x.ItemId);
                table.ForeignKey(
                    name: "FK_PhotoEmbeddings_Photos_ItemId",
                    column: x => x.ItemId,
                    principalTable: "Photos",
                    principalColumn: "ItemId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Photos_ClipState_ClipVersion",
            table: "Photos",
            columns: new[] { "ClipState", "ClipVersion" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PhotoEmbeddings");

        migrationBuilder.DropIndex(
            name: "IX_Photos_ClipState_ClipVersion",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "ClipFailure",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "ClipState",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "ClipVersion",
            table: "Photos");
    }
}
