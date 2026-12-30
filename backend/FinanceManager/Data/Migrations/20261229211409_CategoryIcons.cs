using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinanceManager.Data.Migrations
{
    /// <inheritdoc />
    public partial class CategoryIcons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Icon",
                table: "Categories",
                type: "text",
                nullable: false,
                defaultValue: "tag");

            // The icons of the starter categories that a new user gets at setup, for users who already exist.
            migrationBuilder.Sql(
                """
                UPDATE "Categories" SET "Icon" = starter."Icon"
                FROM (VALUES
                    ('Wohnen', 'home'), ('Lebensmittel', 'shopping-cart'), ('Restaurants', 'tools-kitchen-2'),
                    ('Einkäufe', 'shopping-bag'), ('Mobilität', 'car'), ('Gesundheit', 'heartbeat'),
                    ('Versicherungen', 'shield-check'), ('Freizeit', 'ticket'), ('Reisen', 'plane'),
                    ('Gehalt', 'cash')) AS starter ("Name", "Icon")
                WHERE "Categories"."Name" = starter."Name"
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Icon",
                table: "Categories");
        }
    }
}
