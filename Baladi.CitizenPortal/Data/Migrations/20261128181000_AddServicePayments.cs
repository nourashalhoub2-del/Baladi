using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;

#nullable disable

namespace Baladi.CitizenPortal.Data.Migrations
{
    [DbContext(typeof(CitizenDbContext))]
    [Migration("20261128181000_AddServicePayments")]
    public partial class AddServicePayments : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Some dev installations created this table manually while this migration
            // lacked discovery attributes. Adopt that table without deleting its rows.
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'ServicePayments', N'U') IS NULL
                BEGIN
                    CREATE TABLE ServicePayments (
                        PaymentId uniqueidentifier NOT NULL CONSTRAINT PK_ServicePayments PRIMARY KEY,
                        ReportId uniqueidentifier NULL,
                        CitizenUserId nvarchar(450) NOT NULL,
                        Amount decimal(18,2) NOT NULL,
                        Currency nvarchar(3) NOT NULL,
                        Status nvarchar(20) NOT NULL,
                        Provider nvarchar(40) NOT NULL,
                        ProviderReference nvarchar(64) NULL,
                        CreatedAtUtc datetimeoffset NOT NULL,
                        CompletedAtUtc datetimeoffset NULL,
                        CONSTRAINT FK_ServicePayments_Reports_ReportId FOREIGN KEY (ReportId) REFERENCES Reports(ReportId)
                    );
                END;
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'ServicePayments') AND name = N'IX_ServicePayments_ReportId_CitizenUserId')
                    CREATE UNIQUE INDEX IX_ServicePayments_ReportId_CitizenUserId ON ServicePayments(ReportId, CitizenUserId) WHERE ReportId IS NOT NULL;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "ServicePayments");
        }
    }
}
