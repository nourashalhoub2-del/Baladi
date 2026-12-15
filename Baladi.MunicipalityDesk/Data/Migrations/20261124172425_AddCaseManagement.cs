using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Baladi.MunicipalityDesk.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCaseManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AssignedStaffId",
                table: "Cases",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignedStaffName",
                table: "Cases",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CrewId",
                table: "Cases",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CrewName",
                table: "Cases",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                table: "Cases",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DepartmentName",
                table: "Cases",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "PhotoContent",
                table: "Cases",
                type: "varbinary(max)",
                maxLength: 524288,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoContentType",
                table: "Cases",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Priority",
                table: "Cases",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResolvedAtUtc",
                table: "Cases",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ScheduledForUtc",
                table: "Cases",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SlaDueAtUtc",
                table: "Cases",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Departments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DefaultSlaHours = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Crews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Crews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Crews_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Cases_AssignedStaffId",
                table: "Cases",
                column: "AssignedStaffId");

            migrationBuilder.CreateIndex(
                name: "IX_Cases_CrewId",
                table: "Cases",
                column: "CrewId");

            migrationBuilder.CreateIndex(
                name: "IX_Cases_DepartmentId_Status",
                table: "Cases",
                columns: new[] { "DepartmentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Cases_SlaDueAtUtc",
                table: "Cases",
                column: "SlaDueAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Crews_DepartmentId_Name",
                table: "Crews",
                columns: new[] { "DepartmentId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_Name",
                table: "Departments",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Cases_AspNetUsers_AssignedStaffId",
                table: "Cases",
                column: "AssignedStaffId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Cases_Crews_CrewId",
                table: "Cases",
                column: "CrewId",
                principalTable: "Crews",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Cases_Departments_DepartmentId",
                table: "Cases",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Cases_AspNetUsers_AssignedStaffId",
                table: "Cases");

            migrationBuilder.DropForeignKey(
                name: "FK_Cases_Crews_CrewId",
                table: "Cases");

            migrationBuilder.DropForeignKey(
                name: "FK_Cases_Departments_DepartmentId",
                table: "Cases");

            migrationBuilder.DropTable(
                name: "Crews");

            migrationBuilder.DropTable(
                name: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_Cases_AssignedStaffId",
                table: "Cases");

            migrationBuilder.DropIndex(
                name: "IX_Cases_CrewId",
                table: "Cases");

            migrationBuilder.DropIndex(
                name: "IX_Cases_DepartmentId_Status",
                table: "Cases");

            migrationBuilder.DropIndex(
                name: "IX_Cases_SlaDueAtUtc",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "AssignedStaffId",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "AssignedStaffName",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "CrewId",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "CrewName",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "DepartmentName",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "PhotoContent",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "PhotoContentType",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ResolvedAtUtc",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ScheduledForUtc",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "SlaDueAtUtc",
                table: "Cases");
        }
    }
}
