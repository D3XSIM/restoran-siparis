using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RestoranSiparis.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class UrunSecenekleri : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OptionGroups",
                table: "Products",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "Options",
                table: "OrderItems",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OptionGroups",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "Options",
                table: "OrderItems");
        }
    }
}
