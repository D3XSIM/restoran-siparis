using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RestoranSiparis.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class YedekBellegiVeQrMenu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "BackupCopiedAt",
                table: "Businesses",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BackupDrive",
                table: "Businesses",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PublicMenu",
                table: "Businesses",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BackupCopiedAt",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "BackupDrive",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "PublicMenu",
                table: "Businesses");
        }
    }
}
