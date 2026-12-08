using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pantry.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class GymFrequency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "TrainingDays",
                table: "Profiles",
                newName: "GymFrequency");

            // The old list of weekdays ("Monday,Thursday") becomes how often: under 3, about 3, or 5 and more.
            migrationBuilder.Sql("""
                UPDATE "Profiles" SET "GymFrequency" = CASE
                    WHEN coalesce(array_length(string_to_array("GymFrequency", ','), 1), 0) >= 5 THEN 'FiveOrMore'
                    WHEN coalesce(array_length(string_to_array("GymFrequency", ','), 1), 0) >= 3 THEN 'About3'
                    ELSE 'LessThan3' END;
                """);

            migrationBuilder.CreateTable(
                name: "TrainingDays",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LocalDate = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingDays", x => new { x.UserId, x.LocalDate });
                    table.ForeignKey(
                        name: "FK_TrainingDays_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TrainingDays");

            migrationBuilder.RenameColumn(
                name: "GymFrequency",
                table: "Profiles",
                newName: "TrainingDays");

            // Which weekdays is gone, so nobody has a fixed gym day after going back.
            migrationBuilder.Sql("""UPDATE "Profiles" SET "TrainingDays" = '';""");
        }
    }
}
