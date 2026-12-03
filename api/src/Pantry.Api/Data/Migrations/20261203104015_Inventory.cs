using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pantry.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Inventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ReceiptLine_Products_ProductId",
                table: "ReceiptLine");

            migrationBuilder.DropForeignKey(
                name: "FK_ReceiptLine_Receipts_ReceiptId",
                table: "ReceiptLine");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ReceiptLine",
                table: "ReceiptLine");

            migrationBuilder.RenameTable(
                name: "ReceiptLine",
                newName: "ReceiptLines");

            migrationBuilder.RenameIndex(
                name: "IX_ReceiptLine_ReceiptId",
                table: "ReceiptLines",
                newName: "IX_ReceiptLines_ReceiptId");

            migrationBuilder.RenameIndex(
                name: "IX_ReceiptLine_ProductId",
                table: "ReceiptLines",
                newName: "IX_ReceiptLines_ProductId");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ReceiptLines",
                table: "ReceiptLines",
                column: "Id");

            migrationBuilder.CreateTable(
                name: "InventoryItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceiptLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    QuantityInitial = table.Column<decimal>(type: "numeric(10,1)", precision: 10, scale: 1, nullable: false),
                    QuantityLeft = table.Column<decimal>(type: "numeric(10,1)", precision: 10, scale: 1, nullable: false),
                    Unit = table.Column<string>(type: "text", nullable: false),
                    Location = table.Column<string>(type: "text", nullable: false),
                    PurchasedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    OpenedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ExpirySource = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InventoryItems_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InventoryItems_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InventoryItems_ReceiptLines_ReceiptLineId",
                        column: x => x.ReceiptLineId,
                        principalTable: "ReceiptLines",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ProductRatings",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Rating = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductRatings", x => new { x.UserId, x.ProductId });
                    table.ForeignKey(
                        name: "FK_ProductRatings_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductRatings_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ConsumptionEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(10,1)", precision: 10, scale: 1, nullable: false),
                    Unit = table.Column<string>(type: "text", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LocalDate = table.Column<DateOnly>(type: "date", nullable: false),
                    MealId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsumptionEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConsumptionEvents_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ConsumptionEvents_InventoryItems_InventoryItemId",
                        column: x => x.InventoryItemId,
                        principalTable: "InventoryItems",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ConsumptionEvents_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConsumptionEvents_InventoryItemId",
                table: "ConsumptionEvents",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsumptionEvents_ProductId",
                table: "ConsumptionEvents",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsumptionEvents_UserId_LocalDate",
                table: "ConsumptionEvents",
                columns: new[] { "UserId", "LocalDate" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_ProductId",
                table: "InventoryItems",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_ReceiptLineId",
                table: "InventoryItems",
                column: "ReceiptLineId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_UserId_Status_ExpiresOn",
                table: "InventoryItems",
                columns: new[] { "UserId", "Status", "ExpiresOn" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductRatings_ProductId",
                table: "ProductRatings",
                column: "ProductId");

            migrationBuilder.AddForeignKey(
                name: "FK_ReceiptLines_Products_ProductId",
                table: "ReceiptLines",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_ReceiptLines_Receipts_ReceiptId",
                table: "ReceiptLines",
                column: "ReceiptId",
                principalTable: "Receipts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ReceiptLines_Products_ProductId",
                table: "ReceiptLines");

            migrationBuilder.DropForeignKey(
                name: "FK_ReceiptLines_Receipts_ReceiptId",
                table: "ReceiptLines");

            migrationBuilder.DropTable(
                name: "ConsumptionEvents");

            migrationBuilder.DropTable(
                name: "ProductRatings");

            migrationBuilder.DropTable(
                name: "InventoryItems");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ReceiptLines",
                table: "ReceiptLines");

            migrationBuilder.RenameTable(
                name: "ReceiptLines",
                newName: "ReceiptLine");

            migrationBuilder.RenameIndex(
                name: "IX_ReceiptLines_ReceiptId",
                table: "ReceiptLine",
                newName: "IX_ReceiptLine_ReceiptId");

            migrationBuilder.RenameIndex(
                name: "IX_ReceiptLines_ProductId",
                table: "ReceiptLine",
                newName: "IX_ReceiptLine_ProductId");

            migrationBuilder.AddPrimaryKey(
                name: "PK_ReceiptLine",
                table: "ReceiptLine",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_ReceiptLine_Products_ProductId",
                table: "ReceiptLine",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_ReceiptLine_Receipts_ReceiptId",
                table: "ReceiptLine",
                column: "ReceiptId",
                principalTable: "Receipts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
