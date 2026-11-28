using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Baladi.MunicipalityDesk.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDepartmentAndAiMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Department",
                table: "Cases",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "General Services");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Department",
                table: "Cases");
        }
    }
}
