using Baladi.CitizenPortal.Models;
using Baladi.SharedContracts.Enums;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Data;

public class CitizenDbContext : IdentityDbContext<CitizenUser>
{
    public CitizenDbContext(DbContextOptions<CitizenDbContext> options)
        : base(options)
    {
    }

    public DbSet<Report> Reports => Set<Report>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<ServicePayment> ServicePayments => Set<ServicePayment>();

    public DbSet<PublicServiceItem> PublicServices => Set<PublicServiceItem>();

    public DbSet<PublicAnnouncementItem> PublicAnnouncements => Set<PublicAnnouncementItem>();
    public DbSet<CitizenAppointment> Appointments => Set<CitizenAppointment>();
    public DbSet<ServiceApplication> Applications => Set<ServiceApplication>();
    public DbSet<PublicOffice> Offices => Set<PublicOffice>();
    public DbSet<PublicOfficeHour> OfficeHours => Set<PublicOfficeHour>();
    public DbSet<PublicOfficeClosure> OfficeClosures => Set<PublicOfficeClosure>();
    public DbSet<ScheduleMarker> ScheduleMarkers => Set<ScheduleMarker>();
    public DbSet<AssistantTurn> AssistantTurns => Set<AssistantTurn>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var outbox = modelBuilder.Entity<OutboxMessage>();
        outbox.ToTable("OutboxMessages", table =>
        {
            table.HasCheckConstraint("CK_OutboxMessages_Attempts", "[Attempts] >= 0");
            table.HasCheckConstraint("CK_OutboxMessages_Payload", "ISJSON([Payload]) = 1");
        });
        outbox.HasKey(item => item.MessageId);
        outbox.Property(item => item.MessageId).ValueGeneratedNever();
        outbox.Property(item => item.MessageType).IsRequired().HasMaxLength(200);
        outbox.Property(item => item.RoutingKey).IsRequired().HasMaxLength(255);
        outbox.Property(item => item.Payload).IsRequired();
        outbox.Property(item => item.LastError).HasMaxLength(2000);
        outbox.HasIndex(item => new { item.NextAttemptAtUtc, item.CreatedAtUtc })
            .HasFilter("[PublishedAtUtc] IS NULL");

        var entity = modelBuilder.Entity<Report>();
        entity.ToTable("Reports");
        entity.HasKey(item => item.ReportId);
        entity.Property(item => item.ReportId).ValueGeneratedNever();
        entity.Property(item => item.CaseNumber).IsRequired().HasMaxLength(50);
        entity.HasIndex(item => item.CaseNumber).IsUnique();
        entity.Property(item => item.Category).IsRequired().HasMaxLength(100);
        entity.Property(item => item.SuggestedDepartment).HasMaxLength(100);
        entity.Property(item => item.Description).IsRequired().HasMaxLength(2000);
        entity.Property(item => item.Location).IsRequired().HasMaxLength(500);
        entity.Property(item => item.Status).IsRequired().HasDefaultValue(ReportStatus.Submitted);
        entity.Property(item => item.Version).IsRequired().HasDefaultValue(0L);
        entity.Property(item => item.CreatedAtUtc).IsRequired();
        entity.Property(item => item.UpdatedAtUtc).IsRequired(false);
        entity.Property(item => item.CitizenUserId).HasMaxLength(450);
        entity.HasIndex(item => item.CitizenUserId);
        entity.HasOne(item => item.CitizenUser)
            .WithMany()
            .HasForeignKey(item => item.CitizenUserId)
            .OnDelete(DeleteBehavior.Restrict);

        var payment = modelBuilder.Entity<ServicePayment>();
        payment.ToTable("ServicePayments");
        payment.HasKey(item => item.PaymentId);
        payment.Property(item => item.PaymentId).ValueGeneratedNever();
        payment.Property(item => item.CitizenUserId).IsRequired().HasMaxLength(450);
        payment.Property(item => item.Amount).HasColumnType("decimal(18,2)");
        payment.Property(item => item.Currency).IsRequired().HasMaxLength(3);
        payment.Property(item => item.Status).IsRequired().HasMaxLength(20);
        payment.Property(item => item.Provider).IsRequired().HasMaxLength(40);
        payment.Property(item => item.ProviderReference).HasMaxLength(64);
        payment.Property(item => item.InvoiceNumber).HasMaxLength(40);
        payment.Property(item => item.Description).HasMaxLength(500);
        payment.Property(item => item.ServiceName).HasMaxLength(160);
        payment.HasIndex(item => new { item.ReportId, item.CitizenUserId })
            .IsUnique()
            .HasFilter("[ReportId] IS NOT NULL");
        payment.HasIndex(item => item.InvoiceNumber).IsUnique().HasFilter("[InvoiceNumber] IS NOT NULL");
        payment.HasOne(item => item.Report)
            .WithMany()
            .HasForeignKey(item => item.ReportId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        var service = modelBuilder.Entity<PublicServiceItem>();
        service.ToTable("PublicServices");
        service.HasKey(item => item.ServiceId);
        service.Property(item => item.ServiceId).ValueGeneratedNever();
        service.Property(item => item.NameEn).IsRequired().HasMaxLength(160);
        service.Property(item => item.NameAr).IsRequired().HasMaxLength(160);
        service.Property(item => item.NameFr).IsRequired().HasMaxLength(160);
        service.Property(item => item.SummaryEn).IsRequired().HasMaxLength(1000);
        service.Property(item => item.SummaryAr).IsRequired().HasMaxLength(1000);
        service.Property(item => item.SummaryFr).IsRequired().HasMaxLength(1000);

        var announcement = modelBuilder.Entity<PublicAnnouncementItem>();
        announcement.ToTable("PublicAnnouncements");
        announcement.HasKey(item => item.AnnouncementId);
        announcement.Property(item => item.AnnouncementId).ValueGeneratedNever();
        announcement.Property(item => item.Kind).IsRequired().HasMaxLength(40);
        announcement.Property(item => item.TitleEn).IsRequired().HasMaxLength(200);
        announcement.Property(item => item.TitleAr).IsRequired().HasMaxLength(200);
        announcement.Property(item => item.TitleFr).IsRequired().HasMaxLength(200);
        announcement.Property(item => item.BodyEn).IsRequired().HasMaxLength(4000);
        announcement.Property(item => item.BodyAr).IsRequired().HasMaxLength(4000);
        announcement.Property(item => item.BodyFr).IsRequired().HasMaxLength(4000);

        modelBuilder.Entity<CitizenAppointment>().ToTable("CitizenAppointments").HasKey(item => item.AppointmentId);
        modelBuilder.Entity<CitizenAppointment>().Property(item => item.AppointmentId).ValueGeneratedNever();
        modelBuilder.Entity<CitizenAppointment>().Property(item => item.Reference).HasMaxLength(40);
        modelBuilder.Entity<CitizenAppointment>().HasIndex(item => item.Reference).IsUnique();
        modelBuilder.Entity<ServiceApplication>().ToTable("ServiceApplications").HasKey(item => item.ApplicationId);
        modelBuilder.Entity<ServiceApplication>().Property(item => item.ApplicationId).ValueGeneratedNever();
        modelBuilder.Entity<ServiceApplication>().HasIndex(item => item.Reference).IsUnique();
        modelBuilder.Entity<PublicOffice>().ToTable("PublicOffices").HasKey(item => item.OfficeId);
        modelBuilder.Entity<PublicOffice>().Property(item => item.OfficeId).ValueGeneratedNever();
        modelBuilder.Entity<PublicOfficeHour>().ToTable("PublicOfficeHours").HasKey(item => item.HourId);
        modelBuilder.Entity<PublicOfficeHour>().Property(item => item.HourId).ValueGeneratedNever();
        modelBuilder.Entity<PublicOfficeClosure>().ToTable("PublicOfficeClosures").HasKey(item => item.ClosureId);
        modelBuilder.Entity<PublicOfficeClosure>().Property(item => item.ClosureId).ValueGeneratedNever();
        modelBuilder.Entity<ScheduleMarker>().ToTable("ScheduleMarkers").HasKey(item => item.Id);
        modelBuilder.Entity<AssistantTurn>().ToTable("AssistantTurns").HasKey(item => item.TurnId);
        modelBuilder.Entity<AssistantTurn>().Property(item => item.TurnId).ValueGeneratedNever();
        modelBuilder.Entity<AssistantTurn>().Property(item => item.Text).HasMaxLength(4000);
    }
}
