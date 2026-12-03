using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pantry.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Catalogue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PackAmount",
                table: "Products",
                type: "numeric(10,1)",
                precision: 10,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PackUnit",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SearchText",
                table: "Products",
                type: "text",
                nullable: false,
                computedColumnSql: "' ' || translate(lower(\"Name\" || ' ' || coalesce(\"Brand\", '')), 'čćšžđáàâäãåéèêëíìîïóòôöõőúùûüűůñńňçýřťďěąęśźżѓќйѐѝ', 'ccszdaaaaaaeeeeiiiioooooouuuuuunnncyrtdeaeszzгкиеи')",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_Barcode",
                table: "Products",
                column: "Barcode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_Barcode",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "SearchText",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PackAmount",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PackUnit",
                table: "Products");
        }
    }
}
