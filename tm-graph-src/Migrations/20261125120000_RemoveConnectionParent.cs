using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace tm_graph_src.Migrations;

/// <inheritdoc />
public partial class _20261125120000_RemoveConnectionParent : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Connections_Records_ParentId",
            table: "Connections");

        migrationBuilder.DropIndex(
            name: "IX_Connections_ParentId",
            table: "Connections");

        migrationBuilder.DropColumn(
            name: "ParentId",
            table: "Connections");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ParentId",
            table: "Connections",
            type: "TEXT",
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateIndex(
            name: "IX_Connections_ParentId",
            table: "Connections",
            column: "ParentId");

        migrationBuilder.AddForeignKey(
            name: "FK_Connections_Records_ParentId",
            table: "Connections",
            column: "ParentId",
            principalTable: "Records",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }
}
