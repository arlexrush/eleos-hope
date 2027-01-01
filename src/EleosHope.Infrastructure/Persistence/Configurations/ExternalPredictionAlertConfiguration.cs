using EleosHope.Domain.Alerts.Aggregates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EleosHope.Infrastructure.Persistence.Configurations;

/// <summary>
/// External prediction alerts (ontology Slice 5): one row per
/// published alert, unique by source and reference so re-importing
/// a feed never duplicates it. Territory columns sectorise reads.
/// </summary>
public sealed class ExternalPredictionAlertConfiguration
    : IEntityTypeConfiguration<ExternalPredictionAlert>
{
    public void Configure(EntityTypeBuilder<ExternalPredictionAlert> builder)
    {
        builder.ToTable("external_prediction_alerts");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Ignore(a => a.DomainEvents);

        builder.HasIndex(a => new { a.SourceName, a.ExternalReference })
            .IsUnique();
        builder.HasIndex(a => a.ValidUntil);
        builder.HasIndex(a => a.Severity);

        builder.Property(a => a.SourceKind).HasConversion<string>()
            .HasMaxLength(32).IsRequired();
        builder.Property(a => a.SourceName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.ExternalReference).HasMaxLength(200)
            .IsRequired();
        builder.Property(a => a.Phenomenon).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Headline).HasMaxLength(500).IsRequired();
        builder.Property(a => a.Guidance).HasMaxLength(2000);
        builder.Property(a => a.Severity).HasConversion<string>()
            .HasMaxLength(32).IsRequired();
        builder.Property(a => a.IssuedAt).IsRequired();
        builder.Property(a => a.RegisteredByActorId).IsRequired();
        builder.Property(a => a.ReceivedAt).IsRequired();

        builder.OwnsOne(a => a.Territory, territory =>
        {
            OwnedValueObjects.ConfigureTerritory(territory, "territory");
            territory.HasIndex(t => t.Locality);
        });
        builder.Navigation(a => a.Territory)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .IsRequired();
    }
}
