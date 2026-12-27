using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AStarDev.PhotoAndFileManager.PhotoIndex.Migrations;

/// <inheritdoc />
public partial class _20261212214042_AddPeople : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "Grouped",
            table: "Faces",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "NotAPerson",
            table: "Faces",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<Guid>(
            name: "PersonId",
            table: "Faces",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "Pinned",
            table: "Faces",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "People",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: true),
                Ignored = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_People", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Faces_PersonId",
            table: "Faces",
            column: "PersonId");

        migrationBuilder.AddForeignKey(
            name: "FK_Faces_People_PersonId",
            table: "Faces",
            column: "PersonId",
            principalTable: "People",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Faces_People_PersonId",
            table: "Faces");

        migrationBuilder.DropTable(
            name: "People");

        migrationBuilder.DropIndex(
            name: "IX_Faces_PersonId",
            table: "Faces");

        migrationBuilder.DropColumn(
            name: "Grouped",
            table: "Faces");

        migrationBuilder.DropColumn(
            name: "NotAPerson",
            table: "Faces");

        migrationBuilder.DropColumn(
            name: "PersonId",
            table: "Faces");

        migrationBuilder.DropColumn(
            name: "Pinned",
            table: "Faces");
    }
}
