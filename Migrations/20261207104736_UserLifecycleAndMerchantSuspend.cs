using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniLipila.Migrations
{
    /// <inheritdoc />
    public partial class UserLifecycleAndMerchantSuspend : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:customer_type", "company,individual")
                .Annotation("Npgsql:Enum:merchant_status", "active,pending_approval,rejected,suspended")
                .Annotation("Npgsql:Enum:merchant_type", "partnership,sole_proprietor")
                .Annotation("Npgsql:Enum:payment_status", "failed,pending,successful")
                .Annotation("Npgsql:Enum:payment_type", "collection,disbursement")
                .OldAnnotation("Npgsql:Enum:customer_type", "company,individual")
                .OldAnnotation("Npgsql:Enum:merchant_status", "active,pending_approval,rejected")
                .OldAnnotation("Npgsql:Enum:merchant_type", "partnership,sole_proprietor")
                .OldAnnotation("Npgsql:Enum:payment_status", "failed,pending,successful")
                .OldAnnotation("Npgsql:Enum:payment_type", "collection,disbursement");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "AspNetUsers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeletedBy",
                table: "AspNetUsers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FullName",
                table: "AspNetUsers",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "DeletedBy",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "FullName",
                table: "AspNetUsers");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:customer_type", "company,individual")
                .Annotation("Npgsql:Enum:merchant_status", "active,pending_approval,rejected")
                .Annotation("Npgsql:Enum:merchant_type", "partnership,sole_proprietor")
                .Annotation("Npgsql:Enum:payment_status", "failed,pending,successful")
                .Annotation("Npgsql:Enum:payment_type", "collection,disbursement")
                .OldAnnotation("Npgsql:Enum:customer_type", "company,individual")
                .OldAnnotation("Npgsql:Enum:merchant_status", "active,pending_approval,rejected,suspended")
                .OldAnnotation("Npgsql:Enum:merchant_type", "partnership,sole_proprietor")
                .OldAnnotation("Npgsql:Enum:payment_status", "failed,pending,successful")
                .OldAnnotation("Npgsql:Enum:payment_type", "collection,disbursement");
        }
    }
}
