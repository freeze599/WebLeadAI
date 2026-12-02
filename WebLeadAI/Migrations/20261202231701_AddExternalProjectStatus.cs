using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebLeadAI.Migrations
{
    /// <inheritdoc />
    public partial class AddExternalProjectStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ExternalStatusCheckedAtUtc",
                table: "Leads",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExternalStatusId",
                table: "Leads",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExternalStatusReason",
                table: "Leads",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsExternallyClosed",
                table: "Leads",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExternalStatusCheckedAtUtc",
                table: "Leads");

            migrationBuilder.DropColumn(
                name: "ExternalStatusId",
                table: "Leads");

            migrationBuilder.DropColumn(
                name: "ExternalStatusReason",
                table: "Leads");

            migrationBuilder.DropColumn(
                name: "IsExternallyClosed",
                table: "Leads");
        }
    }
}

