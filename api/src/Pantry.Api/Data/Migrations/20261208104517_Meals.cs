using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pantry.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Meals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MealId",
                table: "MealTemplates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MealId",
                table: "FoodEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "WholeMeal",
                table: "FoodEntries",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "Meals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Ingredients = table.Column<string>(type: "jsonb", nullable: false),
                    SearchText = table.Column<string>(type: "text", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EditedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    EditedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Macros_CarbsG = table.Column<decimal>(type: "numeric(8,1)", precision: 8, scale: 1, nullable: false),
                    Macros_FatG = table.Column<decimal>(type: "numeric(8,1)", precision: 8, scale: 1, nullable: false),
                    Macros_Incomplete = table.Column<bool>(type: "boolean", nullable: false),
                    Macros_Kcal = table.Column<decimal>(type: "numeric(8,1)", precision: 8, scale: 1, nullable: false),
                    Macros_ProteinG = table.Column<decimal>(type: "numeric(8,1)", precision: 8, scale: 1, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Meals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Meals_AspNetUsers_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Meals_AspNetUsers_EditedBy",
                        column: x => x.EditedBy,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MealTemplates_MealId",
                table: "MealTemplates",
                column: "MealId");

            migrationBuilder.CreateIndex(
                name: "IX_FoodEntries_MealId",
                table: "FoodEntries",
                column: "MealId");

            migrationBuilder.CreateIndex(
                name: "IX_Meals_CreatedBy",
                table: "Meals",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_Meals_EditedBy",
                table: "Meals",
                column: "EditedBy");

            migrationBuilder.AddForeignKey(
                name: "FK_FoodEntries_Meals_MealId",
                table: "FoodEntries",
                column: "MealId",
                principalTable: "Meals",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_MealTemplates_Meals_MealId",
                table: "MealTemplates",
                column: "MealId",
                principalTable: "Meals",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FoodEntries_Meals_MealId",
                table: "FoodEntries");

            migrationBuilder.DropForeignKey(
                name: "FK_MealTemplates_Meals_MealId",
                table: "MealTemplates");

            migrationBuilder.DropTable(
                name: "Meals");

            migrationBuilder.DropIndex(
                name: "IX_MealTemplates_MealId",
                table: "MealTemplates");

            migrationBuilder.DropIndex(
                name: "IX_FoodEntries_MealId",
                table: "FoodEntries");

            migrationBuilder.DropColumn(
                name: "MealId",
                table: "MealTemplates");

            migrationBuilder.DropColumn(
                name: "MealId",
                table: "FoodEntries");

            migrationBuilder.DropColumn(
                name: "WholeMeal",
                table: "FoodEntries");
        }
    }
}
