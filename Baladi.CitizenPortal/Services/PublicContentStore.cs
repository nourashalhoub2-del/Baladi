using System.Text.Json;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Models;
using Baladi.SharedContracts;
using Baladi.SharedContracts.Messages;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Services;

public static class PublicContentStore
{
    public const string ServicesSql = """
        IF OBJECT_ID(N'PublicServices', N'U') IS NULL
        CREATE TABLE PublicServices (
            ServiceId uniqueidentifier NOT NULL PRIMARY KEY,
            NameEn nvarchar(160) NOT NULL,
            NameAr nvarchar(160) NOT NULL,
            NameFr nvarchar(160) NOT NULL,
            SummaryEn nvarchar(1000) NOT NULL,
            SummaryAr nvarchar(1000) NOT NULL,
            SummaryFr nvarchar(1000) NOT NULL,
            IsActive bit NOT NULL,
            SortOrder int NOT NULL,
            Version bigint NOT NULL,
            UpdatedAtUtc datetimeoffset NOT NULL
        );
        """;

    public const string AnnouncementsSql = """
        IF OBJECT_ID(N'PublicAnnouncements', N'U') IS NULL
        CREATE TABLE PublicAnnouncements (
            AnnouncementId uniqueidentifier NOT NULL PRIMARY KEY,
            Kind nvarchar(40) NOT NULL,
            TitleEn nvarchar(200) NOT NULL,
            TitleAr nvarchar(200) NOT NULL,
            TitleFr nvarchar(200) NOT NULL,
            BodyEn nvarchar(4000) NOT NULL,
            BodyAr nvarchar(4000) NOT NULL,
            BodyFr nvarchar(4000) NOT NULL,
            PublishEnglish bit NOT NULL,
            PublishArabic bit NOT NULL,
            PublishFrench bit NOT NULL,
            IsPublished bit NOT NULL,
            Version bigint NOT NULL,
            UpdatedAtUtc datetimeoffset NOT NULL
        );
        """;

    public static async Task EnsureAsync(CitizenDbContext db, CancellationToken cancellationToken = default)
    {
        await db.Database.ExecuteSqlRawAsync(ServicesSql, cancellationToken);
        await db.Database.ExecuteSqlRawAsync(AnnouncementsSql, cancellationToken);
        await CivicSchema.EnsureAsync(db, cancellationToken);

        if (await db.PublicServices.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var entry in MunicipalServiceCatalog.Entries)
        {
            db.PublicServices.Add(new PublicServiceItem
            {
                ServiceId = entry.ServiceId,
                NameEn = entry.NameEn,
                NameAr = entry.NameAr,
                NameFr = entry.NameFr,
                SummaryEn = entry.SummaryEn,
                SummaryAr = entry.SummaryAr,
                SummaryFr = entry.SummaryFr,
                IsActive = true,
                RequiresAppointment = entry.SortOrder is 1 or 2 or 3 or 4,
                SortOrder = entry.SortOrder,
                Version = 1,
                UpdatedAtUtc = now
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class PublicContentApplyService
{
    private readonly CitizenDbContext _db;

    public PublicContentApplyService(CitizenDbContext db) => _db = db;

    public async Task ApplyAsync(PublicContentPublished message, CancellationToken cancellationToken)
    {
        if (message.ContentKind == PublicContentKinds.Service)
        {
            var payload = JsonSerializer.Deserialize<PublicServicePayload>(message.Payload)
                ?? throw new InvalidOperationException("Service payload was empty.");
            var existing = await _db.PublicServices.FirstOrDefaultAsync(item => item.ServiceId == payload.ServiceId, cancellationToken);
            if (existing is not null && existing.Version >= message.Version)
            {
                return;
            }

            existing ??= new PublicServiceItem { ServiceId = payload.ServiceId };
            if (_db.Entry(existing).State == EntityState.Detached)
            {
                _db.PublicServices.Add(existing);
            }

            existing.NameEn = payload.NameEn;
            existing.NameAr = payload.NameAr;
            existing.NameFr = payload.NameFr;
            existing.SummaryEn = payload.SummaryEn;
            existing.SummaryAr = payload.SummaryAr;
            existing.SummaryFr = payload.SummaryFr;
            existing.IsActive = payload.IsActive;
            existing.RequiresAppointment = payload.RequiresAppointment;
            existing.FeeAmount = payload.FeeAmount;
            existing.FeeCurrency = payload.FeeCurrency;
            existing.SortOrder = payload.SortOrder;
            existing.Version = message.Version;
            existing.UpdatedAtUtc = payload.UpdatedAtUtc;
        }
        else if (message.ContentKind == PublicContentKinds.Announcement)
        {
            var payload = JsonSerializer.Deserialize<PublicAnnouncementPayload>(message.Payload)
                ?? throw new InvalidOperationException("Announcement payload was empty.");
            var existing = await _db.PublicAnnouncements.FirstOrDefaultAsync(item => item.AnnouncementId == payload.AnnouncementId, cancellationToken);
            if (existing is not null && existing.Version >= message.Version)
            {
                return;
            }

            existing ??= new PublicAnnouncementItem { AnnouncementId = payload.AnnouncementId };
            if (_db.Entry(existing).State == EntityState.Detached)
            {
                _db.PublicAnnouncements.Add(existing);
            }

            existing.Kind = payload.Kind;
            existing.TitleEn = payload.TitleEn;
            existing.TitleAr = payload.TitleAr;
            existing.TitleFr = payload.TitleFr;
            existing.BodyEn = payload.BodyEn;
            existing.BodyAr = payload.BodyAr;
            existing.BodyFr = payload.BodyFr;
            existing.PublishEnglish = payload.PublishEnglish;
            existing.PublishArabic = payload.PublishArabic;
            existing.PublishFrench = payload.PublishFrench;
            existing.IsPublished = payload.IsPublished;
            existing.Version = message.Version;
            existing.UpdatedAtUtc = payload.UpdatedAtUtc;
        }
        else if (message.ContentKind == CivicOperationKinds.Schedule)
        {
            var payload = JsonSerializer.Deserialize<OfficeSchedulePayload>(message.Payload)
                ?? throw new InvalidOperationException("Schedule payload was empty.");
            var marker = await _db.ScheduleMarkers.FirstOrDefaultAsync(item => item.Id == 1, cancellationToken);
            if (marker is not null && marker.Version >= message.Version)
            {
                return;
            }

            await _db.OfficeHours.ExecuteDeleteAsync(cancellationToken);
            await _db.OfficeClosures.ExecuteDeleteAsync(cancellationToken);
            await _db.Offices.ExecuteDeleteAsync(cancellationToken);
            _db.Offices.AddRange(payload.Offices.Select(item => new PublicOffice
            {
                OfficeId = item.OfficeId,
                NameEn = item.NameEn,
                NameAr = item.NameAr,
                NameFr = item.NameFr,
                AddressEn = item.AddressEn,
                AddressAr = item.AddressAr,
                AddressFr = item.AddressFr,
                IsActive = item.IsActive
            }));
            _db.OfficeHours.AddRange(payload.Hours.Select(item => new PublicOfficeHour
            {
                HourId = Guid.NewGuid(),
                OfficeId = item.OfficeId,
                DayOfWeek = item.DayOfWeek,
                IsClosed = item.IsClosed,
                Opens = item.Opens,
                Closes = item.Closes,
                BreakStarts = item.BreakStarts,
                BreakEnds = item.BreakEnds,
                SlotMinutes = item.SlotMinutes,
                Capacity = item.Capacity
            }));
            _db.OfficeClosures.AddRange(payload.Closures.Select(item => new PublicOfficeClosure
            {
                ClosureId = Guid.NewGuid(),
                OfficeId = item.OfficeId,
                Date = item.Date,
                Reason = item.Reason
            }));
            marker ??= new ScheduleMarker { Id = 1 };
            if (_db.Entry(marker).State == EntityState.Detached)
            {
                _db.ScheduleMarkers.Add(marker);
            }

            marker.Version = message.Version;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}