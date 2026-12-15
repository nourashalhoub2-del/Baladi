using System.Text.Json;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Messaging;
using Baladi.MunicipalityDesk.Models;
using Baladi.SharedContracts;
using Baladi.SharedContracts.Messages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Services;

public sealed class MunicipalContentSeeder
{
    private readonly MunicipalityDbContext _db;
    private readonly RabbitMqOptions _options;

    public MunicipalContentSeeder(MunicipalityDbContext db, IOptions<RabbitMqOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await _db.Database.ExecuteSqlRawAsync(MunicipalContentSql.Services, cancellationToken);
        await _db.Database.ExecuteSqlRawAsync(MunicipalContentSql.Announcements, cancellationToken);
        await CivicSchema.EnsureAsync(_db, cancellationToken);

        if (await _db.MunicipalServices.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var entry in MunicipalServiceCatalog.Entries)
        {
            var service = new MunicipalService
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
            };
            _db.MunicipalServices.Add(service);
            _db.OutboxMessages.Add(PublicContentPublisher.ServiceMessage(service, _options.PublicContentRoutingKey));
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}

public static class PublicContentPublisher
{
    public static OutboxMessage ServiceMessage(MunicipalService service, string routingKey)
    {
        var payload = new PublicServicePayload
        {
            ServiceId = service.ServiceId,
            NameEn = service.NameEn,
            NameAr = service.NameAr,
            NameFr = service.NameFr,
            SummaryEn = service.SummaryEn,
            SummaryAr = service.SummaryAr,
            SummaryFr = service.SummaryFr,
            IsActive = service.IsActive,
            RequiresAppointment = service.RequiresAppointment,
            FeeAmount = service.FeeAmount,
            FeeCurrency = service.FeeCurrency,
            SortOrder = service.SortOrder,
            Version = service.Version,
            UpdatedAtUtc = service.UpdatedAtUtc
        };
        return Envelope(service.ServiceId, PublicContentKinds.Service, service.Version, service.UpdatedAtUtc, payload, routingKey);
    }

    public static OutboxMessage AnnouncementMessage(MunicipalAnnouncement announcement, string routingKey)
    {
        var payload = new PublicAnnouncementPayload
        {
            AnnouncementId = announcement.AnnouncementId,
            Kind = announcement.Kind,
            TitleEn = announcement.TitleEn,
            TitleAr = announcement.TitleAr,
            TitleFr = announcement.TitleFr,
            BodyEn = announcement.BodyEn,
            BodyAr = announcement.BodyAr,
            BodyFr = announcement.BodyFr,
            PublishEnglish = announcement.PublishEnglish,
            PublishArabic = announcement.PublishArabic,
            PublishFrench = announcement.PublishFrench,
            IsPublished = announcement.IsPublished,
            Version = announcement.Version,
            UpdatedAtUtc = announcement.UpdatedAtUtc
        };
        return Envelope(announcement.AnnouncementId, PublicContentKinds.Announcement, announcement.Version, announcement.UpdatedAtUtc, payload, routingKey);
    }

    private static OutboxMessage Envelope(Guid contentId, string kind, long version, DateTimeOffset updatedAt, object payload, string routingKey)
    {
        var message = new PublicContentPublished
        {
            MessageId = Guid.NewGuid(),
            ReportId = contentId,
            ContentId = contentId,
            ContentKind = kind,
            Version = version,
            Payload = JsonSerializer.Serialize(payload),
            UpdatedAtUtc = updatedAt
        };
        return new OutboxMessage
        {
            MessageId = message.MessageId,
            MessageType = nameof(PublicContentPublished),
            RoutingKey = routingKey,
            Payload = JsonSerializer.Serialize(message),
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
    }
}

public static class MunicipalContentSql
{
    public const string Services = """
        IF OBJECT_ID(N'MunicipalServices', N'U') IS NULL
        CREATE TABLE MunicipalServices (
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

    public const string Announcements = """
        IF OBJECT_ID(N'MunicipalAnnouncements', N'U') IS NULL
        CREATE TABLE MunicipalAnnouncements (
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
}