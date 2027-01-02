using EleosHope.Domain.Cases.Aggregates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EleosHope.Infrastructure.Persistence.Configurations;

/// <summary>
/// Append-only pattern-dialogue records (Arlex, 2027-01-02,
/// spec v4.12): the agent's question to its monitor about a
/// zone pattern and the monitor's answer. Public area only —
/// never exact locations, affected people or household data.
/// No update/delete path exists; the DbContext guard refuses
/// both, like the audit logs.
/// </summary>
public sealed class PatternDialogueRecordConfiguration
    : IEntityTypeConfiguration<PatternDialogueRecord>
{
    public void Configure(EntityTypeBuilder<PatternDialogueRecord> builder)
    {
        builder.ToTable("pattern_dialogue_records");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Ignore(r => r.DomainEvents);
        builder.Ignore(r => r.NeedsHumanReview);

        builder.HasIndex(r => new { r.MonitorActorId, r.RecordedAt });
        builder.HasIndex(r => new { r.Outcome, r.RecordedAt });

        builder.Property(r => r.PublicArea).HasMaxLength(120).IsRequired();
        builder.Property(r => r.PatternSummary).HasMaxLength(1000).IsRequired();
        builder.Property(r => r.Question).HasMaxLength(1000).IsRequired();
        builder.Property(r => r.Answer).HasMaxLength(2000);
        // 64 like the audit decision columns (Copilot PR #79):
        // MonitorDeclinedToAnswer fits with room to grow.
        builder.Property(r => r.Outcome).HasConversion<string>()
            .HasMaxLength(64).IsRequired();
        builder.Property(r => r.RecordedAt).IsRequired();
    }
}
