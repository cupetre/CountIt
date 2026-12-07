using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pantry.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SharedFoods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProductAliases_UserId_Store_RawFolded",
                table: "ProductAliases");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EditedAt",
                table: "Products",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EditedBy",
                table: "Products",
                type: "uuid",
                nullable: true);

            // Receipt names become shared per shop. Where two people taught the same name, the newest stays.
            migrationBuilder.Sql("""
                DELETE FROM "ProductAliases" a USING "ProductAliases" b
                WHERE a."Store" = b."Store" AND a."RawFolded" = b."RawFolded" AND a."Id" < b."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_ProductAliases_Store_RawFolded",
                table: "ProductAliases",
                columns: new[] { "Store", "RawFolded" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductAliases_UserId",
                table: "ProductAliases",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProductAliases_Store_RawFolded",
                table: "ProductAliases");

            migrationBuilder.DropIndex(
                name: "IX_ProductAliases_UserId",
                table: "ProductAliases");

            migrationBuilder.DropColumn(
                name: "EditedAt",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "EditedBy",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_ProductAliases_UserId_Store_RawFolded",
                table: "ProductAliases",
                columns: new[] { "UserId", "Store", "RawFolded" },
                unique: true);
        }
    }
}
