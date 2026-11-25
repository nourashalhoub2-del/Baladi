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

    public DbSet<TaxCharge> TaxCharges => Set<TaxCharge>();
    public DbSet<TaxPayment> TaxPayments => Set<TaxPayment>();
    public DbSet<BillingAccount> BillingAccounts => Set<BillingAccount>();
    public DbSet<FinanceInbox> FinanceInbox => Set<FinanceInbox>();

    public DbSet<MunicipalAppointment> Appointments => Set<MunicipalAppointment>();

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


        var appointment = modelBuilder.Entity<MunicipalAppointment>();
        appointment.Property(x => x.Reference).HasMaxLength(50).IsRequired();
        appointment.HasIndex(x => x.Reference).IsUnique();
        appointment.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        appointment.Property(x => x.Email).HasMaxLength(256).IsRequired();
        appointment.Property(x => x.Purpose).HasMaxLength(500).IsRequired();
        appointment.Property(x => x.DecisionNote).HasMaxLength(500);
        appointment.Property(x => x.AssignedStaffName).HasMaxLength(200);
        appointment.Property(x => x.Version).IsConcurrencyToken();
        appointment.Property(x => x.CitizenUserId).HasMaxLength(450).IsRequired();
        appointment.HasIndex(x => x.CitizenUserId);
        appointment.HasOne<CitizenUser>().WithMany().HasForeignKey(x => x.CitizenUserId).OnDelete(DeleteBehavior.Restrict);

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
    }
}
