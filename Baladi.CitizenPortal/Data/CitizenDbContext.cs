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

    public DbSet<TaxCharge> TaxCharges => Set<TaxCharge>();
    public DbSet<TaxPayment> TaxPayments => Set<TaxPayment>();
    public DbSet<BillingAccount> BillingAccounts => Set<BillingAccount>();
    public DbSet<FinanceInbox> FinanceInbox => Set<FinanceInbox>();


    public DbSet<PermitRequest> PermitRequests => Set<PermitRequest>();
    public DbSet<PermitSubmission> PermitSubmissions => Set<PermitSubmission>();
    public DbSet<PermitAttachment> PermitAttachments => Set<PermitAttachment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var permit = modelBuilder.Entity<PermitRequest>();
        permit.Property(x => x.Reference).HasMaxLength(50).IsRequired();
        permit.HasIndex(x => x.Reference).IsUnique();
        permit.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        permit.Property(x => x.Email).HasMaxLength(256).IsRequired();
        permit.Property(x => x.Subject).HasMaxLength(200).IsRequired();
        permit.Property(x => x.Details).HasMaxLength(2000).IsRequired();
        permit.Property(x => x.StaffNote).HasMaxLength(1000);
        var submission = modelBuilder.Entity<PermitSubmission>();
        submission.Property(x => x.Note).HasMaxLength(2000).IsRequired();
        submission.Property(x => x.OutcomeReason).HasMaxLength(500);
        submission.HasOne<PermitRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
        var attachment = modelBuilder.Entity<PermitAttachment>();
        attachment.Property(x => x.FileName).HasMaxLength(100).IsRequired();
        attachment.Property(x => x.ContentType).HasMaxLength(40).IsRequired();
        attachment.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
        attachment.Property(x => x.Content).HasMaxLength(Baladi.SharedContracts.Permits.PermitRules.MaxFileBytes).IsRequired();
        attachment.HasOne<PermitRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
        attachment.HasOne<PermitSubmission>().WithMany().HasForeignKey(x => x.SubmissionId).OnDelete(DeleteBehavior.Restrict);
        permit.Property(x => x.LocalRevision).IsConcurrencyToken();
        permit.Property(x => x.CitizenUserId).HasMaxLength(450).IsRequired();
        permit.HasOne<CitizenUser>().WithMany().HasForeignKey(x => x.CitizenUserId).OnDelete(DeleteBehavior.Restrict);
        permit.HasIndex(x => x.CitizenUserId);


        var account = modelBuilder.Entity<BillingAccount>();
        account.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        account.Property(x => x.Email).HasMaxLength(256).IsRequired();
        var charge = modelBuilder.Entity<TaxCharge>();
        charge.Property(x => x.Reference).HasMaxLength(50).IsRequired();
        charge.HasIndex(x => x.Reference).IsUnique();
        charge.Property(x => x.Description).HasMaxLength(500).IsRequired();
        charge.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        charge.Property(x => x.Amount).HasPrecision(18,2);
        charge.HasOne<BillingAccount>().WithMany().HasForeignKey(x => x.BillingAccountId).OnDelete(DeleteBehavior.Restrict);
        var payment = modelBuilder.Entity<TaxPayment>();
        payment.Property(x => x.Reason).HasMaxLength(200);
        payment.HasOne<TaxCharge>().WithMany().HasForeignKey(x => x.ChargeId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<FinanceInbox>().HasKey(x => x.MessageId);
        account.Property(x => x.CitizenUserId).HasMaxLength(450).IsRequired();
        account.HasIndex(x => x.CitizenUserId).IsUnique();
        account.HasOne<CitizenUser>().WithMany().HasForeignKey(x => x.CitizenUserId).OnDelete(DeleteBehavior.Restrict);
        charge.Property(x => x.LocalRevision).IsConcurrencyToken();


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
        entity.Property(x => x.Priority).HasDefaultValue(CasePriority.Normal).HasSentinel((CasePriority)(-1));
        entity.Property(x => x.DepartmentName).HasMaxLength(100);
        entity.Property(x => x.AssignedStaffName).HasMaxLength(200);
        entity.Property(x => x.CrewName).HasMaxLength(100);
        entity.Property(x => x.PhotoContentType).HasMaxLength(30);
        entity.Property(x => x.PhotoContent).HasMaxLength(Baladi.SharedContracts.ReportPhoto.MaxBytes);
        entity.HasIndex(x => x.SlaDueAtUtc);

        entity.Property(item => item.CitizenUserId).HasMaxLength(450);
        entity.HasIndex(item => item.CitizenUserId);
        entity.HasOne(item => item.CitizenUser)
            .WithMany()
            .HasForeignKey(item => item.CitizenUserId)
            .OnDelete(DeleteBehavior.Restrict);

        var servicePayment = modelBuilder.Entity<ServicePayment>();
        servicePayment.ToTable("ServicePayments");
        servicePayment.HasKey(item => item.PaymentId);
        servicePayment.Property(item => item.PaymentId).ValueGeneratedNever();
        servicePayment.Property(item => item.CitizenUserId).IsRequired().HasMaxLength(450);
        servicePayment.Property(item => item.Amount).HasColumnType("decimal(18,2)");
        servicePayment.Property(item => item.Currency).IsRequired().HasMaxLength(3);
        servicePayment.Property(item => item.Status).IsRequired().HasMaxLength(20);
        servicePayment.Property(item => item.Provider).IsRequired().HasMaxLength(40);
        servicePayment.Property(item => item.ProviderReference).HasMaxLength(64);
        servicePayment.Property(item => item.InvoiceNumber).HasMaxLength(40);
        servicePayment.Property(item => item.Description).HasMaxLength(500);
        servicePayment.Property(item => item.ServiceName).HasMaxLength(160);
        servicePayment.HasIndex(item => new { item.ReportId, item.CitizenUserId })
            .IsUnique()
            .HasFilter("[ReportId] IS NOT NULL");
        servicePayment.HasIndex(item => item.InvoiceNumber).IsUnique().HasFilter("[InvoiceNumber] IS NOT NULL");
        servicePayment.HasOne(item => item.Report)
            .WithMany()
            .HasForeignKey(item => item.ReportId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        var service = modelBuilder.Entity<PublicServiceItem>();
        service.Property(item => item.FeeAmount).HasColumnType("decimal(18,2)");
        service.ToTable("PublicServices", table => table.ExcludeFromMigrations());
        service.HasKey(item => item.ServiceId);
        service.Property(item => item.ServiceId).ValueGeneratedNever();
        service.Property(item => item.NameEn).IsRequired().HasMaxLength(160);
        service.Property(item => item.NameAr).IsRequired().HasMaxLength(160);
        service.Property(item => item.NameFr).IsRequired().HasMaxLength(160);
        service.Property(item => item.SummaryEn).IsRequired().HasMaxLength(1000);
        service.Property(item => item.SummaryAr).IsRequired().HasMaxLength(1000);
        service.Property(item => item.SummaryFr).IsRequired().HasMaxLength(1000);

        var announcement = modelBuilder.Entity<PublicAnnouncementItem>();
        announcement.ToTable("PublicAnnouncements", table => table.ExcludeFromMigrations());
        announcement.HasKey(item => item.AnnouncementId);
        announcement.Property(item => item.AnnouncementId).ValueGeneratedNever();
        announcement.Property(item => item.Kind).IsRequired().HasMaxLength(40);
        announcement.Property(item => item.TitleEn).IsRequired().HasMaxLength(200);
        announcement.Property(item => item.TitleAr).IsRequired().HasMaxLength(200);
        announcement.Property(item => item.TitleFr).IsRequired().HasMaxLength(200);
        announcement.Property(item => item.BodyEn).IsRequired().HasMaxLength(4000);
        announcement.Property(item => item.BodyAr).IsRequired().HasMaxLength(4000);
        announcement.Property(item => item.BodyFr).IsRequired().HasMaxLength(4000);

        modelBuilder.Entity<CitizenAppointment>().ToTable("CitizenAppointments", table => table.ExcludeFromMigrations()).HasKey(item => item.AppointmentId);
        modelBuilder.Entity<CitizenAppointment>().Property(item => item.AppointmentId).ValueGeneratedNever();
        modelBuilder.Entity<CitizenAppointment>().Property(item => item.Reference).HasMaxLength(40);
        modelBuilder.Entity<CitizenAppointment>().HasIndex(item => item.Reference).IsUnique();
        modelBuilder.Entity<ServiceApplication>().ToTable("ServiceApplications", table => table.ExcludeFromMigrations()).HasKey(item => item.ApplicationId);
        modelBuilder.Entity<ServiceApplication>().Property(item => item.ApplicationId).ValueGeneratedNever();
        modelBuilder.Entity<ServiceApplication>().HasIndex(item => item.Reference).IsUnique();
        modelBuilder.Entity<PublicOffice>().ToTable("PublicOffices", table => table.ExcludeFromMigrations()).HasKey(item => item.OfficeId);
        modelBuilder.Entity<PublicOffice>().Property(item => item.OfficeId).ValueGeneratedNever();
        modelBuilder.Entity<PublicOfficeHour>().ToTable("PublicOfficeHours", table => table.ExcludeFromMigrations()).HasKey(item => item.HourId);
        modelBuilder.Entity<PublicOfficeHour>().Property(item => item.HourId).ValueGeneratedNever();
        modelBuilder.Entity<PublicOfficeClosure>().ToTable("PublicOfficeClosures", table => table.ExcludeFromMigrations()).HasKey(item => item.ClosureId);
        modelBuilder.Entity<PublicOfficeClosure>().Property(item => item.ClosureId).ValueGeneratedNever();
        modelBuilder.Entity<ScheduleMarker>().ToTable("ScheduleMarkers", table => table.ExcludeFromMigrations()).HasKey(item => item.Id);
        modelBuilder.Entity<AssistantTurn>().ToTable("AssistantTurns", table => table.ExcludeFromMigrations()).HasKey(item => item.TurnId);
        modelBuilder.Entity<AssistantTurn>().Property(item => item.TurnId).ValueGeneratedNever();
        modelBuilder.Entity<AssistantTurn>().Property(item => item.Text).HasMaxLength(4000);
    }
}
