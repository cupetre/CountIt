using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pantry.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlainFoods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LocalName",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "SearchText",
                table: "Products",
                type: "text",
                nullable: false,
                computedColumnSql: "' ' || translate(lower(\"Name\" || ' ' || coalesce(\"Brand\", '') || ' ' || coalesce(\"LocalName\", '')), 'čćšžđáàâäãåéèêëíìîïóòôöõőúùûüűůñńňçýřťďěąęśźżѓќйѐѝ', 'ccszdaaaaaaeeeeiiiioooooouuuuuunnncyrtdeaeszzгкиеи')",
                stored: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldComputedColumnSql: "' ' || translate(lower(\"Name\" || ' ' || coalesce(\"Brand\", '')), 'čćšžđáàâäãåéèêëíìîïóòôöõőúùûüűůñńňçýřťďěąęśźżѓќйѐѝ', 'ccszdaaaaaaeeeeiiiioooooouuuuuunnncyrtdeaeszzгкиеи')",
                oldStored: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LocalName",
                table: "Products");

            migrationBuilder.AlterColumn<string>(
                name: "SearchText",
                table: "Products",
                type: "text",
                nullable: false,
                computedColumnSql: "' ' || translate(lower(\"Name\" || ' ' || coalesce(\"Brand\", '')), 'čćšžđáàâäãåéèêëíìîïóòôöõőúùûüűůñńňçýřťďěąęśźżѓќйѐѝ', 'ccszdaaaaaaeeeeiiiioooooouuuuuunnncyrtdeaeszzгкиеи')",
                stored: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldComputedColumnSql: "' ' || translate(lower(\"Name\" || ' ' || coalesce(\"Brand\", '') || ' ' || coalesce(\"LocalName\", '')), 'čćšžđáàâäãåéèêëíìîïóòôöõőúùûüűůñńňçýřťďěąęśźżѓќйѐѝ', 'ccszdaaaaaaeeeeiiiioooooouuuuuunnncyrtdeaeszzгкиеи')",
                oldStored: true);
        }
    }
}
