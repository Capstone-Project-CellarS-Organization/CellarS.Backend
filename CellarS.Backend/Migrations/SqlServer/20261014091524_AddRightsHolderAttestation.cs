using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CellarS.Backend.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class AddRightsHolderAttestation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "RightsConfirmedAt",
                table: "Books",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RightsHolderName",
                table: "Books",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RightsConfirmedAt",
                table: "Books");

            migrationBuilder.DropColumn(
                name: "RightsHolderName",
                table: "Books");
        }
    }
}
