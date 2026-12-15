using Baladi.MunicipalityDesk.Models;
using Baladi.SharedContracts.Enums;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Data;

public class MunicipalityDbContext : IdentityDbContext<StaffUser>
{
    public MunicipalityDbContext(DbContextOptions<MunicipalityDbContext> options)
        : base(options)
    {
    }

    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Crew> Crews => Set<Crew>();

    public DbSet<MunicipalCase> Cases => Set<MunicipalCase>();

    public DbSet<CaseNote> CaseNotes => Set<CaseNote>();

    public DbSet<CaseHistoryEntry> CaseHistory => Set<CaseHistoryEntry>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<MunicipalService> MunicipalServices => Set<MunicipalService>();

    public DbSet<MunicipalAnnouncement> MunicipalAnnouncements => Set<MunicipalAnnouncement>();
    public DbSet<MunicipalOffice> Offices => Set<MunicipalOffice>();
    public DbSet<MunicipalOfficeHour> OfficeHours => Set<MunicipalOfficeHour>();
    public DbSet<MunicipalOfficeClosure> OfficeClosures => Set<MunicipalOfficeClosure>();
    public DbSet<MunicipalAppointment> Appointments => Set<MunicipalAppointment>();
    public DbSet<MunicipalPayment> Payments => Set<MunicipalPayment>();
    public DbSet<MunicipalApplication> Applications => Set<MunicipalApplication>();
    public DbSet<AssistantTurn> AssistantTurns => Set<AssistantTurn>();

    public DbSet<TaxCharge> TaxCharges => Set<TaxCharge>();
    public DbSet<TaxPayment> TaxPayments => Set<TaxPayment>();
    public DbSet<BillingAccount> BillingAccounts => Set<BillingAccount>();
    public DbSet<FinanceInbox> FinanceInbox => Set<FinanceInbox>();


    public DbSet<PermitRequest> PermitRequests => Set<PermitRequest>();
    public DbSet<PermitSubmission> PermitSubmissions => Set<PermitSubmission>();
    public DbSet<PermitAttachment> PermitAttachments => Set<PermitAttachment>();
    public DbSet<PermitReview> PermitReviews => Set<PermitReview>();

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
        permit.Property(x => x.Version).IsConcurrencyToken();
        var review = modelBuilder.Entity<PermitReview>();
        review.Property(x => x.ActorId).HasMaxLength(450).IsRequired();
        review.Property(x => x.Note).HasMaxLength(1000).IsRequired();
        review.HasOne<PermitRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
        review.HasIndex(x => new { x.RequestId, x.Version }).IsUnique();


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
        charge.Property(x => x.Version).IsConcurrencyToken();
        charge.Property(x => x.IssuedByStaffId).HasMaxLength(450).IsRequired();
        charge.Property(x => x.VoidedByStaffId).HasMaxLength(450);
        charge.Property(x => x.VoidReason).HasMaxLength(200);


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

        var entity = modelBuilder.Entity<MunicipalCase>();
        entity.ToTable("Cases");
        entity.HasKey(item => item.ReportId);
        entity.Property(item => item.ReportId).ValueGeneratedNever();
        entity.Property(item => item.CaseNumber).IsRequired().HasMaxLength(50);
        entity.HasIndex(item => item.CaseNumber).IsUnique();
        entity.Property(item => item.Category).IsRequired().HasMaxLength(100);
        entity.Property(item => item.Department).IsRequired().HasMaxLength(100);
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
        entity.Property(x => x.Version).IsConcurrencyToken();
        entity.Property(x => x.AssignedStaffId).HasMaxLength(450);
        entity.HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<Crew>().WithMany().HasForeignKey(x => x.CrewId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<StaffUser>().WithMany().HasForeignKey(x => x.AssignedStaffId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(x => new { x.DepartmentId, x.Status });
        modelBuilder.Entity<Department>().HasIndex(x => x.Name).IsUnique();
        modelBuilder.Entity<Crew>().HasIndex(x => new { x.DepartmentId, x.Name }).IsUnique();
        modelBuilder.Entity<Crew>().HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);


        var note = modelBuilder.Entity<CaseNote>();
        note.ToTable("CaseNotes");
        note.HasKey(item => item.NoteId);
        note.Property(item => item.NoteId).ValueGeneratedNever();
        note.Property(item => item.Content).IsRequired().HasMaxLength(4000);
        note.Property(item => item.StaffUserId).IsRequired().HasMaxLength(450);
        note.Property(item => item.StaffDisplayName).IsRequired().HasMaxLength(200);
        note.Property(item => item.CreatedAtUtc).IsRequired();
        note.HasIndex(item => item.ReportId);
        note.HasOne(item => item.Case)
            .WithMany()
            .HasForeignKey(item => item.ReportId)
            .HasPrincipalKey(item => item.ReportId)
            .OnDelete(DeleteBehavior.Cascade);

        var history = modelBuilder.Entity<CaseHistoryEntry>();
        history.ToTable("CaseHistory");
        history.HasKey(item => item.HistoryId);
        history.Property(item => item.HistoryId).ValueGeneratedNever();
        history.Property(item => item.EventType).IsRequired().HasMaxLength(100);
        history.Property(item => item.PreviousValue).HasMaxLength(500);
        history.Property(item => item.NewValue).HasMaxLength(500);
        history.Property(item => item.ActorUserId).HasMaxLength(450);
        history.Property(item => item.ActorDisplayName).HasMaxLength(200);
        history.Property(item => item.Description).HasMaxLength(1000);
        history.Property(item => item.OccurredAtUtc).IsRequired();
        history.HasIndex(item => new { item.ReportId, item.OccurredAtUtc });
        history.HasOne(item => item.Case)
            .WithMany()
            .HasForeignKey(item => item.ReportId)
            .HasPrincipalKey(item => item.ReportId)
            .OnDelete(DeleteBehavior.Cascade);

        var service = modelBuilder.Entity<MunicipalService>();
        service.Property(item => item.FeeAmount).HasColumnType("decimal(18,2)");
        service.ToTable("MunicipalServices", table => table.ExcludeFromMigrations());
        service.HasKey(item => item.ServiceId);
        service.Property(item => item.ServiceId).ValueGeneratedNever();
        service.Property(item => item.NameEn).IsRequired().HasMaxLength(160);
        service.Property(item => item.NameAr).IsRequired().HasMaxLength(160);
        service.Property(item => item.NameFr).IsRequired().HasMaxLength(160);
        service.Property(item => item.SummaryEn).IsRequired().HasMaxLength(1000);
        service.Property(item => item.SummaryAr).IsRequired().HasMaxLength(1000);
        service.Property(item => item.SummaryFr).IsRequired().HasMaxLength(1000);

        var announcement = modelBuilder.Entity<MunicipalAnnouncement>();
        announcement.ToTable("MunicipalAnnouncements", table => table.ExcludeFromMigrations());
        announcement.HasKey(item => item.AnnouncementId);
        announcement.Property(item => item.AnnouncementId).ValueGeneratedNever();
        announcement.Property(item => item.Kind).IsRequired().HasMaxLength(40);
        announcement.Property(item => item.TitleEn).IsRequired().HasMaxLength(200);
        announcement.Property(item => item.TitleAr).IsRequired().HasMaxLength(200);
        announcement.Property(item => item.TitleFr).IsRequired().HasMaxLength(200);
        announcement.Property(item => item.BodyEn).IsRequired().HasMaxLength(4000);
        announcement.Property(item => item.BodyAr).IsRequired().HasMaxLength(4000);
        announcement.Property(item => item.BodyFr).IsRequired().HasMaxLength(4000);

        modelBuilder.Entity<MunicipalOffice>().ToTable("MunicipalOffices", table => table.ExcludeFromMigrations()).HasKey(item => item.OfficeId);
        modelBuilder.Entity<MunicipalOffice>().Property(item => item.OfficeId).ValueGeneratedNever();
        modelBuilder.Entity<MunicipalOfficeHour>().ToTable("MunicipalOfficeHours", table => table.ExcludeFromMigrations()).HasKey(item => item.HourId);
        modelBuilder.Entity<MunicipalOfficeHour>().Property(item => item.HourId).ValueGeneratedNever();
        modelBuilder.Entity<MunicipalOfficeClosure>().ToTable("MunicipalOfficeClosures", table => table.ExcludeFromMigrations()).HasKey(item => item.ClosureId);
        modelBuilder.Entity<MunicipalOfficeClosure>().Property(item => item.ClosureId).ValueGeneratedNever();
        modelBuilder.Entity<MunicipalAppointment>().ToTable("MunicipalAppointments", table => table.ExcludeFromMigrations()).HasKey(item => item.AppointmentId);
        modelBuilder.Entity<MunicipalAppointment>().Property(item => item.AppointmentId).ValueGeneratedNever();
        modelBuilder.Entity<MunicipalAppointment>().HasIndex(item => item.Reference).IsUnique();
        modelBuilder.Entity<MunicipalPayment>().ToTable("MunicipalPayments", table => table.ExcludeFromMigrations()).HasKey(item => item.PaymentId);
        modelBuilder.Entity<MunicipalPayment>().Property(item => item.PaymentId).ValueGeneratedNever();
        modelBuilder.Entity<MunicipalPayment>().Property(item => item.Amount).HasColumnType("decimal(18,2)");
        modelBuilder.Entity<MunicipalApplication>().ToTable("MunicipalApplications", table => table.ExcludeFromMigrations()).HasKey(item => item.ApplicationId);
        modelBuilder.Entity<MunicipalApplication>().Property(item => item.ApplicationId).ValueGeneratedNever();
        modelBuilder.Entity<AssistantTurn>().ToTable("AssistantTurns", table => table.ExcludeFromMigrations()).HasKey(item => item.TurnId);
        modelBuilder.Entity<AssistantTurn>().Property(item => item.TurnId).ValueGeneratedNever();
        modelBuilder.Entity<AssistantTurn>().Property(item => item.Text).HasMaxLength(4000);
    }
}
