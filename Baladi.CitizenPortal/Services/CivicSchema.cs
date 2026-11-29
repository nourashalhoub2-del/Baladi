using Baladi.CitizenPortal.Data;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Services;

public static class CivicSchema
{
    public static async Task EnsureAsync(CitizenDbContext db, CancellationToken cancellationToken = default)
    {
        foreach (var statement in new[]
        {
            "IF COL_LENGTH('PublicServices', 'RequiresAppointment') IS NULL ALTER TABLE PublicServices ADD RequiresAppointment bit NOT NULL CONSTRAINT DF_PublicServices_Visit DEFAULT 0;",
            "IF COL_LENGTH('PublicServices', 'FeeAmount') IS NULL ALTER TABLE PublicServices ADD FeeAmount decimal(18,2) NULL;",
            "IF COL_LENGTH('PublicServices', 'FeeCurrency') IS NULL ALTER TABLE PublicServices ADD FeeCurrency nvarchar(3) NULL;",
            "IF COL_LENGTH('ServicePayments', 'ServiceId') IS NULL AND EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_ServicePayments_Reports_ReportId') ALTER TABLE ServicePayments DROP CONSTRAINT FK_ServicePayments_Reports_ReportId;",
            "IF COL_LENGTH('ServicePayments', 'ServiceId') IS NULL AND EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ServicePayments_ReportId_CitizenUserId') DROP INDEX IX_ServicePayments_ReportId_CitizenUserId ON ServicePayments;",
            "IF COL_LENGTH('ServicePayments', 'ServiceId') IS NULL ALTER TABLE ServicePayments ALTER COLUMN ReportId uniqueidentifier NULL;",
            "IF COL_LENGTH('ServicePayments', 'ServiceId') IS NULL ALTER TABLE ServicePayments ADD ServiceId uniqueidentifier NULL, Description nvarchar(500) NULL, ServiceName nvarchar(160) NULL, InvoiceNumber nvarchar(40) NULL, Version bigint NOT NULL CONSTRAINT DF_ServicePayments_Version DEFAULT 1;",
            "IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ServicePayments_ReportId_CitizenUserId') CREATE UNIQUE INDEX IX_ServicePayments_ReportId_CitizenUserId ON ServicePayments(ReportId, CitizenUserId) WHERE ReportId IS NOT NULL;",
            "IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_ServicePayments_Reports_ReportId') ALTER TABLE ServicePayments ADD CONSTRAINT FK_ServicePayments_Reports_ReportId FOREIGN KEY (ReportId) REFERENCES Reports(ReportId);",
            "IF COL_LENGTH('ServicePayments', 'InvoiceNumber') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ServicePayments_InvoiceNumber') CREATE UNIQUE INDEX IX_ServicePayments_InvoiceNumber ON ServicePayments(InvoiceNumber) WHERE InvoiceNumber IS NOT NULL;",
            "IF COL_LENGTH('ServicePayments', 'Category') IS NULL ALTER TABLE ServicePayments ADD Category nvarchar(40) NOT NULL CONSTRAINT DF_ServicePayments_Category DEFAULT 'municipal-fee';",
            "IF COL_LENGTH('ServicePayments', 'ProviderMode') IS NULL ALTER TABLE ServicePayments ADD ProviderMode nvarchar(20) NOT NULL CONSTRAINT DF_ServicePayments_Mode DEFAULT 'sandbox';"
        })
        {
            await db.Database.ExecuteSqlRawAsync(statement, cancellationToken);
        }

        foreach (var statement in new[]
        {
            """
            IF OBJECT_ID(N'CitizenAppointments', N'U') IS NULL
            CREATE TABLE CitizenAppointments (
                AppointmentId uniqueidentifier NOT NULL PRIMARY KEY,
                Reference nvarchar(40) NOT NULL,
                CitizenUserId nvarchar(450) NOT NULL,
                ServiceId uniqueidentifier NOT NULL,
                ServiceName nvarchar(160) NOT NULL,
                OfficeId uniqueidentifier NOT NULL,
                OfficeName nvarchar(160) NOT NULL,
                StartsAtUtc datetimeoffset NOT NULL,
                EndsAtUtc datetimeoffset NOT NULL,
                Status nvarchar(20) NOT NULL,
                Notes nvarchar(1000) NULL,
                Version bigint NOT NULL,
                UpdatedAtUtc datetimeoffset NOT NULL);
            """,
            "IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_CitizenAppointments_Reference') CREATE UNIQUE INDEX IX_CitizenAppointments_Reference ON CitizenAppointments(Reference);",
            """
            IF OBJECT_ID(N'ServiceApplications', N'U') IS NULL
            CREATE TABLE ServiceApplications (
                ApplicationId uniqueidentifier NOT NULL PRIMARY KEY,
                Reference nvarchar(40) NOT NULL,
                CitizenUserId nvarchar(450) NOT NULL,
                ServiceId uniqueidentifier NOT NULL,
                ServiceName nvarchar(160) NOT NULL,
                Details nvarchar(2000) NOT NULL,
                Status nvarchar(20) NOT NULL,
                Version bigint NOT NULL,
                UpdatedAtUtc datetimeoffset NOT NULL);
            """,
            "IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ServiceApplications_Reference') CREATE UNIQUE INDEX IX_ServiceApplications_Reference ON ServiceApplications(Reference);",
            """
            IF OBJECT_ID(N'PublicOffices', N'U') IS NULL
            CREATE TABLE PublicOffices (
                OfficeId uniqueidentifier NOT NULL PRIMARY KEY,
                NameEn nvarchar(160) NOT NULL, NameAr nvarchar(160) NOT NULL, NameFr nvarchar(160) NOT NULL,
                AddressEn nvarchar(300) NOT NULL, AddressAr nvarchar(300) NOT NULL, AddressFr nvarchar(300) NOT NULL,
                IsActive bit NOT NULL);
            IF OBJECT_ID(N'PublicOfficeHours', N'U') IS NULL
            CREATE TABLE PublicOfficeHours (
                HourId uniqueidentifier NOT NULL PRIMARY KEY,
                OfficeId uniqueidentifier NOT NULL,
                DayOfWeek int NOT NULL,
                IsClosed bit NOT NULL,
                Opens nvarchar(5) NOT NULL,
                Closes nvarchar(5) NOT NULL,
                BreakStarts nvarchar(5) NULL,
                BreakEnds nvarchar(5) NULL,
                SlotMinutes int NOT NULL,
                Capacity int NOT NULL);
            IF OBJECT_ID(N'PublicOfficeClosures', N'U') IS NULL
            CREATE TABLE PublicOfficeClosures (
                ClosureId uniqueidentifier NOT NULL PRIMARY KEY,
                OfficeId uniqueidentifier NOT NULL,
                Date date NOT NULL,
                Reason nvarchar(200) NOT NULL);
            IF OBJECT_ID(N'ScheduleMarkers', N'U') IS NULL
            CREATE TABLE ScheduleMarkers (Id int NOT NULL PRIMARY KEY, Version bigint NOT NULL);
            IF OBJECT_ID(N'AssistantTurns', N'U') IS NULL
            CREATE TABLE AssistantTurns (
                TurnId uniqueidentifier NOT NULL PRIMARY KEY,
                UserId nvarchar(450) NOT NULL,
                Role nvarchar(20) NOT NULL,
                Text nvarchar(4000) NOT NULL,
                CreatedAtUtc datetimeoffset NOT NULL);
            """
        })
        {
            await db.Database.ExecuteSqlRawAsync(statement, cancellationToken);
        }
    }
}