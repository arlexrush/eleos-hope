using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EleosHope.Infrastructure.Persistence.Configurations;

public sealed class CommitmentConfiguration : IEntityTypeConfiguration<Commitment>
{
    public void Configure(EntityTypeBuilder<Commitment> builder)
    {
        builder.ToTable("commitments");
        builder.HasKey(c => c.Id);
        // Optimistic concurrency via PostgreSQL's xmin system column (no DDL):
        // a stale accept/decline racing the deadline watcher's expiry claim
        // fails on save instead of overwriting the Expired transition.
        builder.Property<uint>("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Ignore(c => c.DomainEvents);

        // References to other aggregates are by id only (no FK across aggregates).
        builder.HasIndex(c => c.CaseId);
        builder.HasIndex(c => c.ProviderId);
        builder.HasIndex(c => c.OfferId);
        // One live proposal per case and offer, enforced by the
        // database (2026-12-31): concurrent coordination runs (event
        // handlers racing the deadline-watcher sweep) both assessed
        // "no pending proposal" and both proposed, because the
        // capacity offer lives in its own table without a concurrency
        // token. The loser now fails on save and its retry sees the
        // pending proposal instead of duplicating it.
        builder.HasIndex(c => new { c.CaseId, c.OfferId })
            .IsUnique()
            .HasFilter("\"Status\" = 'Proposed'");
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(c => c.ExpiresAt).IsRequired();
        builder.Property(c => c.NearbyAlertSentAt);
        builder.Property(c => c.DepartureConfirmedAt);
        builder.Property(c => c.ArrivalConfirmedAt);
        builder.Property(c => c.PickupAddress).HasMaxLength(300);
        builder.Property(c => c.PickupLatitude);
        builder.Property(c => c.PickupLongitude);
        builder.Property(c => c.Vehicle).HasConversion<string>().HasMaxLength(32);
        builder.Ignore(c => c.IsActive);
        builder.Ignore(c => c.IsCovering);

        builder.HasMany(c => c.Legs).WithOne()
            .HasForeignKey("CommitmentId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Legs).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class CommitmentLegConfiguration : IEntityTypeConfiguration<CommitmentLeg>
{
    public void Configure(EntityTypeBuilder<CommitmentLeg> builder)
    {
        builder.ToTable("commitment_legs");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Description).HasMaxLength(1000).IsRequired();
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
    }
}
