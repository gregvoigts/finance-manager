using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinanceManager.Data.Migrations
{
    /// <inheritdoc />
    public partial class PendingMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Pending",
                table: "MovementSides",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "NewestStatementDate",
                table: "Accounts",
                type: "date",
                nullable: true);

            // The dates of earlier imports were not recorded. A statement contains no later bookings than its own date.
            migrationBuilder.Sql(
                """
                UPDATE "Accounts" SET "NewestStatementDate" =
                    (SELECT MAX("BookingDate") FROM "MovementSides" WHERE "AccountId" = "Accounts"."Id")
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Pending",
                table: "MovementSides");

            migrationBuilder.DropColumn(
                name: "NewestStatementDate",
                table: "Accounts");
        }
    }
}
