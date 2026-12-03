using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pantry.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReceiptText : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Text",
                table: "Receipts",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Text",
                table: "Receipts");
        }
    }
}
