using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jabez.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInvoiceBuyerTaxId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BuyerTaxId",
                table: "WriteOffItems",
                type: "nvarchar(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NoBuyerTaxIdReason",
                table: "WriteOffItems",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyerTaxId",
                table: "TravelWriteOffItems",
                type: "nvarchar(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NoBuyerTaxIdReason",
                table: "TravelWriteOffItems",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyerTaxId",
                table: "TravelPaymentRequestItems",
                type: "nvarchar(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NoBuyerTaxIdReason",
                table: "TravelPaymentRequestItems",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyerTaxId",
                table: "InvoiceItems",
                type: "nvarchar(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NoBuyerTaxIdReason",
                table: "InvoiceItems",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuyerTaxId",
                table: "WriteOffItems");

            migrationBuilder.DropColumn(
                name: "NoBuyerTaxIdReason",
                table: "WriteOffItems");

            migrationBuilder.DropColumn(
                name: "BuyerTaxId",
                table: "TravelWriteOffItems");

            migrationBuilder.DropColumn(
                name: "NoBuyerTaxIdReason",
                table: "TravelWriteOffItems");

            migrationBuilder.DropColumn(
                name: "BuyerTaxId",
                table: "TravelPaymentRequestItems");

            migrationBuilder.DropColumn(
                name: "NoBuyerTaxIdReason",
                table: "TravelPaymentRequestItems");

            migrationBuilder.DropColumn(
                name: "BuyerTaxId",
                table: "InvoiceItems");

            migrationBuilder.DropColumn(
                name: "NoBuyerTaxIdReason",
                table: "InvoiceItems");
        }
    }
}
