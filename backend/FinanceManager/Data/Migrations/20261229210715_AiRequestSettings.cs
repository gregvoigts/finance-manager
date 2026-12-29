using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinanceManager.Data.Migrations
{
    /// <inheritdoc />
    public partial class AiRequestSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The defaults of the settings. They are not part of the model, where 0 examples would be replaced by them.
            migrationBuilder.AddColumn<int>(
                name: "ExamplesPerTransaction",
                table: "AiSettings",
                type: "integer",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<int>(
                name: "TimeLimitMinutes",
                table: "AiSettings",
                type: "integer",
                nullable: false,
                defaultValue: 10);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExamplesPerTransaction",
                table: "AiSettings");

            migrationBuilder.DropColumn(
                name: "TimeLimitMinutes",
                table: "AiSettings");
        }
    }
}
