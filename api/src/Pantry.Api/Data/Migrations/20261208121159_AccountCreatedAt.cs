using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pantry.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AccountCreatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "AspNetUsers",
                type: "timestamp with time zone",
                nullable: true);

            // Accounts made before this: the earliest sign of them, their invite or the first thing they logged or scanned.
            migrationBuilder.Sql("""
                UPDATE "AspNetUsers" u SET "CreatedAt" = coalesce(least(
                    (SELECT min(i."InvitedAt") FROM "Invites" i WHERE upper(i."Email") = u."NormalizedEmail"),
                    (SELECT min(f."LoggedAt") FROM "FoodEntries" f WHERE f."UserId" = u."Id"),
                    (SELECT min(r."UploadedAt") FROM "Receipts" r WHERE r."UserId" = u."Id")), now());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "AspNetUsers");
        }
    }
}
