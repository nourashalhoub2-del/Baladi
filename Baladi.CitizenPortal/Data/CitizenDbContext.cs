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
