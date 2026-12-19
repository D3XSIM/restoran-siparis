using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RestoranSiparis.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class OzelGorunum : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Corners",
                table: "Businesses",
                type: "TEXT",
                nullable: false,
                defaultValue: "Normal");

            migrationBuilder.AddColumn<string>(
                name: "ReceiptFooter",
                table: "Businesses",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ReceiptHeader",
                table: "Businesses",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "ReceiptLogo",
                table: "Businesses",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "TableColor",
                table: "Businesses",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Corners",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "ReceiptFooter",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "ReceiptHeader",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "ReceiptLogo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "TableColor",
                table: "Businesses");
        }
    }
}
