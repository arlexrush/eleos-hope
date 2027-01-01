using EleosHope.Domain.Audit.Aggregates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EleosHope.Infrastructure.Persistence.Configurations;

/// <summary>
/// Append-only confirmation audit (Arlex, 2026-12-29). Exactly one
/// entry per commitment and kind: the unique index makes a duplicate
/// confirmation record impossible even if two requests race, matching
/// the idempotent handlers. UPDATE/DELETE are rejected by a database
/// trigger created in the migration, not only by application code.
/// </summary>
public sealed class ConfirmationAuditEntryConfiguration
    : IEntityTypeConfiguration<ConfirmationAuditEntry>
{
    public void Configure(EntityTypeBuilder<ConfirmationAuditEntry> builder)
    {
        builder.ToTable("confirmation_audit_entries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Ignore(e => e.DomainEvents);

        builder.HasIndex(e => new { e.CommitmentId, e.Kind }).IsUnique();
        builder.HasIndex(e => new { e.CaseId, e.OccurredAt });
        builder.HasIndex(e => e.ConfirmedByActorId);

        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(e => e.ConfirmerRole).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(e => e.PreviousStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(e => e.NewStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(e => e.Channel).HasConversion<string>().HasMaxLength(32).IsRequired();
        // Same NotificationKind enum as actor_notifications: same
        // width, so a 33-character kind can never overflow here
        // either (Copilot PR #79).
        builder.Property(e => e.NotificationKind).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(e => e.OccurredAt).IsRequired();
    }
}
