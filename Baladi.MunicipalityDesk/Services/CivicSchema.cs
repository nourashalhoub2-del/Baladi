using Baladi.MunicipalityDesk.Data;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Services;

public static class CivicSchema
{
    public static async Task EnsureAsync(MunicipalityDbContext db, CancellationToken cancellationToken = default)
    {
        await db.Database.ExecuteSqlRawAsync("""
            IF COL_LENGTH('MunicipalServices', 'RequiresAppointment') IS NULL
                ALTER TABLE MunicipalServices ADD RequiresAppointment bit NOT NULL CONSTRAINT DF_MunicipalServices_Visit DEFAULT 0;
            IF COL_LENGTH('MunicipalServices', 'FeeAmount') IS NULL
                ALTER TABLE MunicipalServices ADD FeeAmount decimal(18,2) NULL;
            IF COL_LENGTH('MunicipalServices', 'FeeCurrency') IS NULL
                ALTER TABLE MunicipalServices ADD FeeCurrency nvarchar(3) NULL;
            IF OBJECT_ID(N'MunicipalOffices', N'U') IS NULL
            CREATE TABLE MunicipalOffices (
                OfficeId uniqueidentifier NOT NULL PRIMARY KEY,
                NameEn nvarchar(160) NOT NULL, NameAr nvarchar(160) NOT NULL, NameFr nvarchar(160) NOT NULL,
                AddressEn nvarchar(300) NOT NULL, AddressAr nvarchar(300) NOT NULL, AddressFr nvarchar(300) NOT NULL,
                IsActive bit NOT NULL);
            IF OBJECT_ID(N'MunicipalOfficeHours', N'U') IS NULL
            CREATE TABLE MunicipalOfficeHours (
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
            IF OBJECT_ID(N'MunicipalOfficeClosures', N'U') IS NULL
            CREATE TABLE MunicipalOfficeClosures (
                ClosureId uniqueidentifier NOT NULL PRIMARY KEY,
                OfficeId uniqueidentifier NOT NULL,
                Date date NOT NULL,
                Reason nvarchar(200) NOT NULL);
            IF OBJECT_ID(N'MunicipalAppointments', N'U') IS NULL
            CREATE TABLE MunicipalAppointments (
                AppointmentId uniqueidentifier NOT NULL PRIMARY KEY,
                Reference nvarchar(40) NOT NULL,
                CitizenUserId nvarchar(450) NOT NULL,
                CitizenName nvarchar(200) NULL,
                ServiceId uniqueidentifier NOT NULL,
                ServiceName nvarchar(160) NOT NULL,
                OfficeId uniqueidentifier NOT NULL,
                StartsAtUtc datetimeoffset NOT NULL,
                EndsAtUtc datetimeoffset NOT NULL,
                Status nvarchar(20) NOT NULL,
                Notes nvarchar(1000) NULL,
                Reason nvarchar(500) NULL,
                Version bigint NOT NULL,
                UpdatedAtUtc datetimeoffset NOT NULL);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MunicipalAppointments_Reference')
                CREATE UNIQUE INDEX IX_MunicipalAppointments_Reference ON MunicipalAppointments(Reference);
            IF OBJECT_ID(N'MunicipalPayments', N'U') IS NULL
            CREATE TABLE MunicipalPayments (
                PaymentId uniqueidentifier NOT NULL PRIMARY KEY,
                InvoiceNumber nvarchar(40) NOT NULL,
                CitizenUserId nvarchar(450) NOT NULL,
                ServiceName nvarchar(160) NOT NULL,
                Description nvarchar(500) NOT NULL,
                Amount decimal(18,2) NOT NULL,
                Currency nvarchar(3) NOT NULL,
                Status nvarchar(20) NOT NULL,
                ProviderReference nvarchar(64) NULL,
                Version bigint NOT NULL,
                UpdatedAtUtc datetimeoffset NOT NULL);
            IF OBJECT_ID(N'MunicipalApplications', N'U') IS NULL
            CREATE TABLE MunicipalApplications (
                ApplicationId uniqueidentifier NOT NULL PRIMARY KEY,
                Reference nvarchar(40) NOT NULL,
                CitizenUserId nvarchar(450) NOT NULL,
                ServiceId uniqueidentifier NOT NULL,
                ServiceName nvarchar(160) NOT NULL,
                Details nvarchar(2000) NOT NULL,
                Status nvarchar(20) NOT NULL,
                Version bigint NOT NULL,
                UpdatedAtUtc datetimeoffset NOT NULL);
            IF OBJECT_ID(N'AssistantTurns', N'U') IS NULL
            CREATE TABLE AssistantTurns (
                TurnId uniqueidentifier NOT NULL PRIMARY KEY,
                UserId nvarchar(450) NOT NULL,
                Role nvarchar(20) NOT NULL,
                Text nvarchar(4000) NOT NULL,
                CreatedAtUtc datetimeoffset NOT NULL);
            IF OBJECT_ID(N'CivicSeedMarkers', N'U') IS NULL
            CREATE TABLE CivicSeedMarkers (Name nvarchar(80) NOT NULL PRIMARY KEY);
            """, cancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            "IF COL_LENGTH('MunicipalPayments', 'Category') IS NULL ALTER TABLE MunicipalPayments ADD Category nvarchar(40) NOT NULL CONSTRAINT DF_MunicipalPayments_Category DEFAULT 'municipal-fee';",
            cancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            "IF COL_LENGTH('MunicipalPayments', 'ProviderMode') IS NULL ALTER TABLE MunicipalPayments ADD ProviderMode nvarchar(20) NOT NULL CONSTRAINT DF_MunicipalPayments_Mode DEFAULT 'sandbox';",
            cancellationToken);
    }
}