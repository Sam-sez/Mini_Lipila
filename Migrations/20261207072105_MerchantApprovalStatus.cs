using Microsoft.EntityFrameworkCore.Migrations;
using MiniLipila.Models;

#nullable disable

namespace MiniLipila.Migrations
{
    /// <inheritdoc />
    public partial class MerchantApprovalStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:customer_type", "company,individual")
                .Annotation("Npgsql:Enum:merchant_status", "active,pending_approval,rejected")
                .Annotation("Npgsql:Enum:merchant_type", "partnership,sole_proprietor")
                .Annotation("Npgsql:Enum:payment_status", "failed,pending,successful")
                .Annotation("Npgsql:Enum:payment_type", "collection,disbursement")
                .OldAnnotation("Npgsql:Enum:customer_type", "company,individual")
                .OldAnnotation("Npgsql:Enum:merchant_type", "partnership,sole_proprietor")
                .OldAnnotation("Npgsql:Enum:payment_status", "failed,pending,successful")
                .OldAnnotation("Npgsql:Enum:payment_type", "collection,disbursement");

            migrationBuilder.AddColumn<MerchantStatus>(
                name: "Status",
                table: "Merchants",
                type: "merchant_status",
                nullable: false,
                // existing merchants were admin-created and trusted: they backfill as Active.
                // every creation path sets the status explicitly, so this default only
                // matters for the backfill.
                defaultValue: MerchantStatus.Active);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Status",
                table: "Merchants");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:customer_type", "company,individual")
                .Annotation("Npgsql:Enum:merchant_type", "partnership,sole_proprietor")
                .Annotation("Npgsql:Enum:payment_status", "failed,pending,successful")
                .Annotation("Npgsql:Enum:payment_type", "collection,disbursement")
                .OldAnnotation("Npgsql:Enum:customer_type", "company,individual")
                .OldAnnotation("Npgsql:Enum:merchant_status", "active,pending_approval,rejected")
                .OldAnnotation("Npgsql:Enum:merchant_type", "partnership,sole_proprietor")
                .OldAnnotation("Npgsql:Enum:payment_status", "failed,pending,successful")
                .OldAnnotation("Npgsql:Enum:payment_type", "collection,disbursement");
        }
    }
}
