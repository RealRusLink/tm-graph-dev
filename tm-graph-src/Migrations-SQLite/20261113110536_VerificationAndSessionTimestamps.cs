using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace tm_graph_src.Migrations;

/// <inheritdoc />
public partial class _20261113110536_VerificationAndSessionTimestamps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "Email",
            table: "Users",
            type: "TEXT",
            nullable: true,
            oldClrType: typeof(string),
            oldType: "TEXT");

        migrationBuilder.CreateTable(
            name: "VerificationAttempts",
            columns: table => new
            {
                Id = table.Column<string>(type: "TEXT", nullable: false),
                UserId = table.Column<string>(type: "TEXT", nullable: false),
                PendingEmail = table.Column<string>(type: "TEXT", nullable: false),
                CodeHash = table.Column<string>(type: "TEXT", nullable: false),
                TokenHash = table.Column<string>(type: "TEXT", nullable: false),
                Reason = table.Column<int>(type: "INTEGER", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                Result = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VerificationAttempts", x => x.Id);
                table.ForeignKey(
                    name: "FK_VerificationAttempts_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_VerificationAttempts_CodeHash",
            table: "VerificationAttempts",
            column: "CodeHash");

        migrationBuilder.CreateIndex(
            name: "IX_VerificationAttempts_PendingEmail",
            table: "VerificationAttempts",
            column: "PendingEmail");

        migrationBuilder.CreateIndex(
            name: "IX_VerificationAttempts_TokenHash",
            table: "VerificationAttempts",
            column: "TokenHash");

        migrationBuilder.CreateIndex(
            name: "IX_VerificationAttempts_UserId",
            table: "VerificationAttempts",
            column: "UserId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "VerificationAttempts");

        migrationBuilder.AlterColumn<string>(
            name: "Email",
            table: "Users",
            type: "TEXT",
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "TEXT",
            oldNullable: true);
    }
}
