using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FinanceManager.Data.Migrations
{
    /// <inheritdoc />
    public partial class AccountIbans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Accounts_Id_UserId",
                table: "Accounts",
                columns: new[] { "Id", "UserId" });

            migrationBuilder.CreateTable(
                name: "AccountIbans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AccountId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Iban = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountIbans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AccountIbans_Accounts_AccountId_UserId",
                        columns: x => new { x.AccountId, x.UserId },
                        principalTable: "Accounts",
                        principalColumns: new[] { "Id", "UserId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_UserId",
                table: "Accounts",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountIbans_AccountId_UserId",
                table: "AccountIbans",
                columns: new[] { "AccountId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountIbans_UserId_Iban",
                table: "AccountIbans",
                columns: new[] { "UserId", "Iban" },
                unique: true);

            migrationBuilder.Sql(
                """
                INSERT INTO "AccountIbans" ("AccountId", "UserId", "Iban")
                SELECT "Id", "UserId", "Iban" FROM "Accounts" WHERE "Iban" IS NOT NULL ORDER BY "Id"
                """);

            migrationBuilder.DropIndex(
                name: "IX_Accounts_UserId_Iban",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "Iban",
                table: "Accounts");
        }

        /// <inheritdoc />
        /// <remarks>An account keeps only the IBAN that was added first. The others are lost.</remarks>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Iban",
                table: "Accounts",
                type: "text",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "Accounts" SET "Iban" =
                    (SELECT "Iban" FROM "AccountIbans" WHERE "AccountId" = "Accounts"."Id" ORDER BY "Id" LIMIT 1)
                """);

            migrationBuilder.DropTable(
                name: "AccountIbans");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Accounts_Id_UserId",
                table: "Accounts");

            migrationBuilder.DropIndex(
                name: "IX_Accounts_UserId",
                table: "Accounts");

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_UserId_Iban",
                table: "Accounts",
                columns: new[] { "UserId", "Iban" },
                unique: true);
        }
    }
}
