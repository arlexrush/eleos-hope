using EleosHope.Domain.Audit.Aggregates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EleosHope.Infrastructure.Persistence.Configurations;

/// <summary>
/// Append-only family-unification audit (ontology Slice 3): one entry
/// per decision, evidence and absorbed counts, never exact locations
/// or variable values. No update/delete path exists; the DbContext
/// guard refuses both, like the confirmation audit.
/// </summary>
public sealed class CaseUnificationAuditEntryConfiguration
    : IEntityTypeConfiguration<CaseUnificationAuditEntry>
{
    public void Configure(EntityTypeBuilder<CaseUnificationAuditEntry> builder)
    {
        builder.ToTable("case_unification_audit_entries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Ignore(e => e.DomainEvents);

        builder.HasIndex(e => new { e.CaseId, e.OccurredAt });
        builder.HasIndex(e => e.RelatedCaseId);
        builder.HasIndex(e => e.IncomingReporterActorId);

        // 64, not 32: FamilyMemberVerificationRequested is 33
        // characters and overflowed the column, rolling back the
        // whole second-member report (Copilot PR #79).
        builder.Property(e => e.Decision).HasConversion<string>()
            .HasMaxLength(64).IsRequired();
        builder.Property(e => e.EventType).HasConversion<string>()
            .HasMaxLength(64).IsRequired();
        builder.Property(e => e.Evidence).HasMaxLength(1000).IsRequired();
        builder.Property(e => e.ConflictingVariableKeys).HasMaxLength(1000);
        builder.Property(e => e.OccurredAt).IsRequired();
    }
}
