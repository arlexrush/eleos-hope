using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EleosHope.Infrastructure.Persistence.Configurations;

public sealed class CareCaseConfiguration : IEntityTypeConfiguration<CareCase>
{
    public void Configure(EntityTypeBuilder<CareCase> builder)
    {
        builder.ToTable("care_cases");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Ignore(c => c.DomainEvents);

        builder.Property(c => c.ReportedByActorId).IsRequired();
        // Optimistic concurrency (Copilot PR #83): a writer that
        // loaded the case before a household update fails its
        // save instead of overwriting that update; the sweep
        // reloads and recomputes on its next tick.
        builder.Property(c => c.Version).IsConcurrencyToken();
        builder.HasIndex(c => c.ReportedByActorId);
        builder.Property(c => c.PeopleCount).IsRequired();
        builder.Property(c => c.ReportedAt).IsRequired();
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(c => c.Outcome).HasMaxLength(2000);
        builder.Property(c => c.ClosureReason).HasMaxLength(2000);

        // Ontology classification (Slice 1, 2026-12-31). Defaults keep
        // pre-ontology rows valid: layer Individual, type FoodWater
        // (the handler infers the real type from needs on new
        // reports), language of the Valencia pilot.
        builder.Property(c => c.Layer).HasConversion<string>().HasMaxLength(32)
            .IsRequired().HasDefaultValue(EleosHope.Domain.Cases.Enums.IncidentLayer.Individual);
        builder.Property(c => c.EventType).HasConversion<string>().HasMaxLength(64)
            .IsRequired().HasDefaultValue(EleosHope.Domain.Cases.Enums.IncidentEventType.FoodWater);
        builder.Property(c => c.Language).HasMaxLength(16).IsRequired()
            .HasDefaultValue("es");
        builder.HasIndex(c => new { c.Layer, c.EventType });

        // Territory the incident was born in (Slice 4): sectorises
        // official actors by geographic competence.
        builder.OwnsOne(c => c.Territory, territory =>
        {
            OwnedValueObjects.ConfigureTerritory(territory, "territory");
            territory.HasIndex(t => t.Locality);
        });
        builder.Navigation(c => c.Territory)
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .IsRequired();

        // Sensitive: exact location, geography point, never in public views.
        builder.Property(c => c.ExactLocation)
            .HasConversion(GeoPointConversion.Converter)
            .HasColumnType(GeoPointConversion.GeographyPointColumnType)
            .IsRequired();

        builder.OwnsOne(c => c.PublicLocation, publicLocation =>
        {
            publicLocation.Property(p => p.Area)
                .HasColumnName("public_area").HasMaxLength(200).IsRequired();
        });
        builder.Navigation(c => c.PublicLocation).IsRequired();

        builder.OwnsOne(c => c.Urgency, urgency =>
        {
            urgency.Property(u => u.Level)
                .HasColumnName("urgency_level").HasConversion<string>().HasMaxLength(32).IsRequired();
            urgency.Property(u => u.Reason).HasColumnName("urgency_reason").HasMaxLength(1000);
        });
        builder.Navigation(c => c.Urgency).IsRequired();

        builder.OwnsOne(c => c.Consent, consent =>
        {
            consent.Property(x => x.Status)
                .HasColumnName("consent_status").HasConversion<string>().HasMaxLength(32).IsRequired();
            consent.Property(x => x.Note).HasColumnName("consent_note").HasMaxLength(1000);
        });
        builder.Navigation(c => c.Consent).IsRequired();

        builder.HasMany(c => c.Observations).WithOne()
            .HasForeignKey("CareCaseId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Observations).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Required FK: removing a need from the aggregate (an
        // annulled report reverting its summed requirements,
        // Arlex, 2027-01-01) deletes the row instead of
        // orphaning it with a null case.
        builder.HasMany(c => c.Needs).WithOne()
            .HasForeignKey("CareCaseId").IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Needs).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(c => c.ResourcesAtScene).WithOne()
            .HasForeignKey("CareCaseId").IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.ResourcesAtScene).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(c => c.Variables).WithOne()
            .HasForeignKey("CareCaseId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Variables).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Family unification (Slice 3): every reporter of the unified
        // household report, and the doubtful-relation flag.
        builder.Property(c => c.PossibleDuplicateOfCaseId);
        builder.HasIndex(c => c.PossibleDuplicateOfCaseId);
        builder.HasMany(c => c.Reporters).WithOne()
            .HasForeignKey("CareCaseId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Reporters).UsePropertyAccessMode(PropertyAccessMode.Field);

        // External family contributions (Arlex, 2027-01-01):
        // requirements summed into the family's report from
        // outside, with no reporter access attached.
        builder.HasMany(c => c.ExternalContributions).WithOne()
            .HasForeignKey("CareCaseId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.ExternalContributions)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        // Computed filter over ExternalContributions, not a
        // second navigation (Arlex, 2027-01-01).
        builder.Ignore(c => c.PendingFamilyVerifications);

        // Household baseline declarations (Copilot PR #83):
        // annulment recomputes from these plus surviving
        // contributions, never from intermediate snapshots.
        builder.HasMany(c => c.HouseholdDeclarations).WithOne()
            .HasForeignKey("CareCaseId").IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.HouseholdDeclarations)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class ObservationConfiguration : IEntityTypeConfiguration<Observation>
{
    public void Configure(EntityTypeBuilder<Observation> builder)
    {
        builder.ToTable("case_observations");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Description).HasMaxLength(4000).IsRequired();
    }
}

public sealed class CaseNeedConfiguration : IEntityTypeConfiguration<CaseNeed>
{
    public void Configure(EntityTypeBuilder<CaseNeed> builder)
    {
        builder.ToTable("case_needs");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.Property(n => n.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(n => n.Note).HasMaxLength(1000);
    }
}

public sealed class ResourceAtSceneConfiguration : IEntityTypeConfiguration<ResourceAtScene>
{
    public void Configure(EntityTypeBuilder<ResourceAtScene> builder)
    {
        builder.ToTable("case_resources_at_scene");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(r => r.Note).HasMaxLength(1000);
    }
}

public sealed class IncidentVariableConfiguration
    : IEntityTypeConfiguration<EleosHope.Domain.Cases.Entities.IncidentVariable>
{
    public void Configure(
        EntityTypeBuilder<EleosHope.Domain.Cases.Entities.IncidentVariable> builder)
    {
        builder.ToTable("case_incident_variables");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.Key).HasMaxLength(64).IsRequired();
        builder.Property(v => v.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(v => v.TextValue).HasMaxLength(1000);
        builder.HasIndex("CareCaseId", nameof(
            EleosHope.Domain.Cases.Entities.IncidentVariable.Key)).IsUnique();
    }
}

public sealed class CaseReporterConfiguration : IEntityTypeConfiguration<CaseReporter>
{
    public void Configure(EntityTypeBuilder<CaseReporter> builder)
    {
        builder.ToTable("case_reporters");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.ActorId).IsRequired();
        builder.HasIndex("CareCaseId", nameof(CaseReporter.ActorId)).IsUnique();
        builder.HasIndex(r => r.ActorId);
        // Declared link with the family (Arlex, 2027-01-01).
        builder.Property(r => r.Link).HasConversion<string>().HasMaxLength(32);
    }
}

public sealed class ExternalFamilyContributionConfiguration
    : IEntityTypeConfiguration<ExternalFamilyContribution>
{
    public void Configure(EntityTypeBuilder<ExternalFamilyContribution> builder)
    {
        builder.ToTable("case_external_contributions");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.ActorId).IsRequired();
        builder.HasIndex(c => c.ActorId);
        builder.Property(c => c.Link).HasConversion<string>()
            .HasMaxLength(32).IsRequired();
        builder.Property(c => c.ReportedAt).IsRequired();
        // Second-member verification by confirmation of the first
        // household reporter (Arlex, 2027-01-01). Existing rows
        // were never asked: NotRequested.
        builder.Property(c => c.VerificationStatus).HasConversion<string>()
            .HasMaxLength(32).IsRequired()
            .HasDefaultValue(EleosHope.Domain.Cases.Enums
                .FamilyMemberVerificationStatus.NotRequested);
        builder.Property(c => c.VerificationRequestedAt);
        builder.Property(c => c.VerificationDecidedAt);
        builder.Property(c => c.VerificationDecidedByActorId);
        builder.HasIndex(c => c.VerificationStatus);
        // Summed requirements recorded as they landed, so a
        // report annulled for lack of an answer within half an
        // hour reverts exactly them (Arlex, 2027-01-01).
        builder.Property(c => c.UrgencyBeforeContribution)
            .HasConversion<string>().HasMaxLength(32);
        builder.Property(c => c.UrgencyReasonBeforeContribution)
            .HasMaxLength(1000);
        builder.Property(c => c.ContributedUrgencyLevel)
            .HasConversion<string>().HasMaxLength(32);
        builder.HasMany(c => c.Effects).WithOne()
            .HasForeignKey("ExternalFamilyContributionId").IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Effects)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class ExternalContributionEffectConfiguration
    : IEntityTypeConfiguration<ExternalContributionEffect>
{
    public void Configure(
        EntityTypeBuilder<ExternalContributionEffect> builder)
    {
        builder.ToTable("case_external_contribution_effects");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Type).HasConversion<string>()
            .HasMaxLength(32).IsRequired();
        builder.Property(e => e.DeclaredNote).HasMaxLength(1000);
        builder.HasIndex(e => e.NeedId);
    }
}

public sealed class HouseholdDeclarationConfiguration
    : IEntityTypeConfiguration<HouseholdDeclaration>
{
    public void Configure(EntityTypeBuilder<HouseholdDeclaration> builder)
    {
        builder.ToTable("case_household_declarations");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.ActorId).IsRequired();
        builder.Property(d => d.DeclaredAt).IsRequired();
        builder.Property(d => d.Type).HasConversion<string>()
            .HasMaxLength(32);
        builder.Property(d => d.Note).HasMaxLength(1000);
        builder.Property(d => d.UrgencyLevel).HasConversion<string>()
            .HasMaxLength(32);
        builder.Property(d => d.UrgencyReason).HasMaxLength(1000);
        builder.HasIndex("CareCaseId", nameof(HouseholdDeclaration.Type));
    }
}
