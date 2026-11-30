using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Baladi.CitizenPortal.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCaseManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AssignedStaffName",
                table: "Reports",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CrewName",
                table: "Reports",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DepartmentName",
                table: "Reports",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "PhotoContent",
                table: "Reports",
                type: "varbinary(max)",
                maxLength: 524288,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoContentType",
                table: "Reports",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Priority",
                table: "Reports",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResolvedAtUtc",
                table: "Reports",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ScheduledForUtc",
                table: "Reports",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SlaDueAtUtc",
                table: "Reports",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Reports_SlaDueAtUtc",
                table: "Reports",
                column: "SlaDueAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Reports_SlaDueAtUtc",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "AssignedStaffName",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "CrewName",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "DepartmentName",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "PhotoContent",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "PhotoContentType",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "ResolvedAtUtc",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "ScheduledForUtc",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "SlaDueAtUtc",
                table: "Reports");
        }
    }
}
