using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace tm_graph_src.Migrations;

/// <inheritdoc />
public partial class _20261124094555_VerificationSystem : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_VerificationAttempts_PendingEmail",
            table: "VerificationAttempts");

        migrationBuilder.RenameColumn(
            name: "Result",
            table: "VerificationAttempts",
            newName: "Status");

        migrationBuilder.CreateIndex(
            name: "IX_VerificationAttempts_PendingEmail",
            table: "VerificationAttempts",
            column: "PendingEmail",
            unique: true,
            filter: "\"Status\" = 0");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_VerificationAttempts_PendingEmail",
            table: "VerificationAttempts");

        migrationBuilder.RenameColumn(
            name: "Status",
            table: "VerificationAttempts",
            newName: "Result");

        migrationBuilder.CreateIndex(
            name: "IX_VerificationAttempts_PendingEmail",
            table: "VerificationAttempts",
            column: "PendingEmail");
    }
}
