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

    public DbSet<MunicipalCase> Cases => Set<MunicipalCase>();

    public DbSet<CaseNote> CaseNotes => Set<CaseNote>();

    public DbSet<CaseHistoryEntry> CaseHistory => Set<CaseHistoryEntry>();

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
    }
}
