using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Baladi.CitizenPortal.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSuggestedDepartmentToReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SuggestedDepartment",
                table: "Reports",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SuggestedDepartment",
                table: "Reports");
        }
    }
}
