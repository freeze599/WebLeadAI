using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebLeadAI.Migrations
{
    /// <inheritdoc />
    public partial class AddRegionalAccessAndProjectMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BidCount",
                table: "Leads",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BudgetAmount",
                table: "Leads",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BudgetCurrency",
                table: "Leads",
                type: "TEXT",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ExternalProjectId",
                table: "Leads",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsRegionRestricted",
                table: "Leads",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastVerifiedAtUtc",
                table: "Leads",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegionRestrictionReason",
                table: "Leads",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SubmissionDeadlineUtc",
                table: "Leads",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BidCount",
                table: "Leads");

            migrationBuilder.DropColumn(
                name: "BudgetAmount",
                table: "Leads");

            migrationBuilder.DropColumn(
                name: "BudgetCurrency",
                table: "Leads");

            migrationBuilder.DropColumn(
                name: "ExternalProjectId",
                table: "Leads");

            migrationBuilder.DropColumn(
                name: "IsRegionRestricted",
                table: "Leads");

            migrationBuilder.DropColumn(
                name: "LastVerifiedAtUtc",
                table: "Leads");

            migrationBuilder.DropColumn(
                name: "RegionRestrictionReason",
                table: "Leads");

            migrationBuilder.DropColumn(
                name: "SubmissionDeadlineUtc",
                table: "Leads");
        }
    }
}
