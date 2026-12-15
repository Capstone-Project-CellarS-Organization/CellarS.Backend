using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CellarS.Backend.Migrations
{
    /// <inheritdoc />
    public partial class AddReaderFontPreference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "UseDyslexicFont",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UseDyslexicFont",
                table: "Users");
        }
    }
}
