using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EleosHope.Infrastructure.Persistence.Configurations;

public sealed class ProviderConfiguration : IEntityTypeConfiguration<Provider>
{
    public void Configure(EntityTypeBuilder<Provider> builder)
    {
        builder.ToTable("providers");
        builder.HasKey(p => p.Id);
        // Optimistic concurrency via PostgreSQL's xmin system column (no DDL):
        // concurrent reserve/release of the same provider's capacity cannot
        // silently lost-update each other; the loser fails and retries.
        builder.Property<uint>("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Ignore(p => p.DomainEvents);

        // One provider profile per actor (matches IProviderRepository.GetByActorIdAsync).
        builder.HasIndex(p => p.ActorId).IsUnique();
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(p => p.DisplayName).HasMaxLength(200).IsRequired();

        // Institutional profile (ontology Slice 4): official kind,
        // verification status/decision, territory of competence and
        // declared attending layers. Existing providers default to
        // community layers Individual+Family and no institution.
        builder.Property(p => p.OfficialKind)
            .HasColumnName("OfficialServiceKind")
            .HasConversion<string>().HasMaxLength(32);
        builder.Property(p => p.InstitutionalStatus).HasConversion<string>()
            .HasMaxLength(32).IsRequired()
            .HasDefaultValue(
                EleosHope.Domain.Providers.Enums.InstitutionalVerificationStatus.None);
        builder.Property(p => p.InstitutionalDecidedByActorId);
        builder.Property(p => p.InstitutionalDecidedAt);
        builder.Property(p => p.InstitutionalDecisionNote).HasMaxLength(1000);
        builder.HasIndex(p => p.InstitutionalStatus);
        builder.Property<List<string>>("_attendingLayerNames")
            .HasColumnName("AttendingLayers")
            .HasColumnType("text[]")
            .IsRequired()
            .HasDefaultValueSql("ARRAY['Individual','Family']::text[]");
        builder.OwnsOne(p => p.Territory,
            territory => OwnedValueObjects.ConfigureTerritory(territory, "territory"));
        builder.Navigation(p => p.Territory)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .IsRequired();

        builder.HasMany(p => p.Nodes).WithOne()
            .HasForeignKey("ProviderId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Nodes).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(p => p.CapacityOffers).WithOne()
            .HasForeignKey("ProviderId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.CapacityOffers).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(p => p.TransportOffers).WithOne()
            .HasForeignKey("ProviderId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.TransportOffers).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class ProviderNodeConfiguration : IEntityTypeConfiguration<ProviderNode>
{
    public void Configure(EntityTypeBuilder<ProviderNode> builder)
    {
        builder.ToTable("provider_nodes");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.Property(n => n.Name).HasMaxLength(200).IsRequired();
        builder.Property(n => n.Address).HasMaxLength(300);

        builder.OwnsOne(n => n.Area, area => OwnedValueObjects.ConfigureServiceArea(area, "area"));
        builder.Navigation(n => n.Area).IsRequired();
    }
}

public sealed class CapacityOfferConfiguration : IEntityTypeConfiguration<CapacityOffer>
{
    public void Configure(EntityTypeBuilder<CapacityOffer> builder)
    {
        builder.ToTable("capacity_offers");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();

        // NodeId references a ProviderNode by id inside the aggregate; kept as a
        // plain column (no cross-child FK) to avoid insert-order coupling.
        builder.HasIndex(o => o.NodeId);
        builder.Property(o => o.Resource).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.HasIndex(o => o.Resource);
        builder.Property(o => o.LastConfirmedAt).IsRequired();
        builder.Property(o => o.ExpiresAt).IsRequired();
        builder.Property(o => o.Title).HasMaxLength(120);
        builder.Property(o => o.Description).HasMaxLength(600);
        builder.Property(o => o.ImageKey).HasMaxLength(121);
        builder.HasIndex(o => o.ExpiresAt);

        builder.OwnsOne(o => o.Capacity, capacity =>
        {
            capacity.Property(c => c.Total).HasColumnName("capacity_total").IsRequired();
            capacity.Property(c => c.Reserved).HasColumnName("capacity_reserved").IsRequired();
            capacity.Ignore(c => c.Available);
        });
        builder.Navigation(o => o.Capacity).IsRequired();

        builder.OwnsOne(o => o.Schedule, schedule => OwnedValueObjects.ConfigureSchedule(schedule, "schedule"));
        builder.Navigation(o => o.Schedule).IsRequired();
    }
}

public sealed class TransportOfferConfiguration : IEntityTypeConfiguration<TransportOffer>
{
    public void Configure(EntityTypeBuilder<TransportOffer> builder)
    {
        builder.ToTable("transport_offers");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Mode).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.OwnsOne(o => o.Area, area => OwnedValueObjects.ConfigureServiceArea(area, "area"));
        builder.Navigation(o => o.Area).IsRequired();

        builder.OwnsOne(o => o.Schedule, schedule => OwnedValueObjects.ConfigureSchedule(schedule, "schedule"));
        builder.Navigation(o => o.Schedule).IsRequired();
    }
}
