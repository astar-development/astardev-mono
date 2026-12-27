using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212211753_AddFaces : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "FaceFailure",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "FaceState",
            table: "Photos",
            type: "TEXT",
            nullable: false,
            defaultValue: "Pending");

        migrationBuilder.AddColumn<string>(
            name: "FaceVersion",
            table: "Photos",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Faces",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                ItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                Left = table.Column<float>(type: "REAL", nullable: false),
                Top = table.Column<float>(type: "REAL", nullable: false),
                Width = table.Column<float>(type: "REAL", nullable: false),
                Height = table.Column<float>(type: "REAL", nullable: false),
                Landmarks = table.Column<byte[]>(type: "BLOB", nullable: false),
                Score = table.Column<float>(type: "REAL", nullable: false),
                Sharpness = table.Column<float>(type: "REAL", nullable: false),
                Embedding = table.Column<byte[]>(type: "BLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Faces", x => x.Id);
                table.ForeignKey(
                    name: "FK_Faces_Photos_ItemId",
                    column: x => x.ItemId,
                    principalTable: "Photos",
                    principalColumn: "ItemId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Photos_FaceState_FaceVersion",
            table: "Photos",
            columns: new[] { "FaceState", "FaceVersion" });

        migrationBuilder.CreateIndex(
            name: "IX_Faces_ItemId",
            table: "Faces",
            column: "ItemId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Faces");

        migrationBuilder.DropIndex(
            name: "IX_Photos_FaceState_FaceVersion",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "FaceFailure",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "FaceState",
            table: "Photos");

        migrationBuilder.DropColumn(
            name: "FaceVersion",
            table: "Photos");
    }
}
