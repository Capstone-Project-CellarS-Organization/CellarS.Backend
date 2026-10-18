using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CellarS.Backend.Migrations
{
    /// <inheritdoc />
    public partial class SyncSqliteModel : Migration
    {
        /// <inheritdoc />
        
protected override void Up(MigrationBuilder migrationBuilder)
{
    migrationBuilder.AddColumn<DateTime>(
        name: "EmailVerificationExpiresAt",
        table: "Users",
        type: "TEXT",
        nullable: true);

    migrationBuilder.AddColumn<string>(
        name: "EmailVerificationTokenHash",
        table: "Users",
        type: "TEXT",
        maxLength: 64,
        nullable: true);

    migrationBuilder.AddColumn<bool>(
        name: "EmailVerified",
        table: "Users",
        type: "INTEGER",
        nullable: false,
        defaultValue: true);

    migrationBuilder.AddColumn<DateTime>(
        name: "RightsConfirmedAt",
        table: "Books",
        type: "TEXT",
        nullable: true);

    migrationBuilder.AddColumn<string>(
        name: "RightsHolderName",
        table: "Books",
        type: "TEXT",
        maxLength: 200,
        nullable: true);
}


        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EmailVerificationExpiresAt",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "EmailVerificationTokenHash",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "EmailVerified",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "LicenseName",
                table: "Books");

            migrationBuilder.DropColumn(
                name: "RightsConfirmedAt",
                table: "Books");

            migrationBuilder.DropColumn(
                name: "RightsEvidenceUrl",
                table: "Books");

            migrationBuilder.DropColumn(
                name: "RightsHolderName",
                table: "Books");

            migrationBuilder.DropColumn(
                name: "RightsType",
                table: "Books");
        }
    }
}
