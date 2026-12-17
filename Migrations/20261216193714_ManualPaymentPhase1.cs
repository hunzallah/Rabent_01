using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rabbent.Api.Migrations
{
    /// <inheritdoc />
    public partial class ManualPaymentPhase1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PaymentReceiptContentType",
                table: "Orders",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentReceiptOriginalName",
                table: "Orders",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentReceiptPath",
                table: "Orders",
                type: "nvarchar(260)",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "PaymentReceiptSizeBytes",
                table: "Orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentReference",
                table: "Orders",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentRejectedAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentRejectionReason",
                table: "Orders",
                type: "nvarchar(600)",
                maxLength: 600,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentStatus",
                table: "Orders",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "AwaitingCollection");

            // EXEC defers name resolution: a generated script puts this in the same batch as the ALTER TABLE above.
            migrationBuilder.Sql("EXEC(N'UPDATE [Orders] SET [PaymentStatus] = ''AwaitingCollection'' WHERE [PaymentMethod] = ''COD'' OR [PaymentMethod] IS NULL OR [PaymentMethod] = '''';');");

            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentSubmittedAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentVerifiedAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentVerifiedByName",
                table: "Orders",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaymentVerifiedByUserId",
                table: "Orders",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OrderPaymentAudits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: true),
                    ActorName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Action = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    OldPaymentStatus = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    NewPaymentStatus = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderPaymentAudits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderPaymentAudits_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OrderPaymentAudits_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PaymentSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentMethod = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    AccountHolderName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    AccountNumber = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    Instructions = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentSettings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_PaymentReference",
                table: "Orders",
                column: "PaymentReference");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_PaymentVerifiedByUserId",
                table: "Orders",
                column: "PaymentVerifiedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderPaymentAudits_ActorUserId",
                table: "OrderPaymentAudits",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderPaymentAudits_OrderId",
                table: "OrderPaymentAudits",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentSettings_PaymentMethod",
                table: "PaymentSettings",
                column: "PaymentMethod",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Users_PaymentVerifiedByUserId",
                table: "Orders",
                column: "PaymentVerifiedByUserId",
                principalTable: "Users",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Users_PaymentVerifiedByUserId",
                table: "Orders");

            migrationBuilder.DropTable(
                name: "OrderPaymentAudits");

            migrationBuilder.DropTable(
                name: "PaymentSettings");

            migrationBuilder.DropIndex(
                name: "IX_Orders_PaymentReference",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_PaymentVerifiedByUserId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentReceiptContentType",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentReceiptOriginalName",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentReceiptPath",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentReceiptSizeBytes",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentReference",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentRejectedAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentRejectionReason",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentStatus",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentSubmittedAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentVerifiedAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentVerifiedByName",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentVerifiedByUserId",
                table: "Orders");
        }
    }
}
