using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RideFlow.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRazorpayPaymentFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GatewayOrderId",
                table: "PaymentTransactions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GatewayPaymentId",
                table: "PaymentTransactions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GatewayProvider",
                table: "PaymentTransactions",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "GatewayRefundId",
                table: "PaymentTransactions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "GatewaySignatureVerified",
                table: "PaymentTransactions",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PaidAt",
                table: "PaymentTransactions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_GatewayOrderId",
                table: "PaymentTransactions",
                column: "GatewayOrderId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentTransactions_GatewayOrderId",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "GatewayOrderId",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "GatewayPaymentId",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "GatewayProvider",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "GatewayRefundId",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "GatewaySignatureVerified",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "PaymentTransactions");
        }
    }
}
