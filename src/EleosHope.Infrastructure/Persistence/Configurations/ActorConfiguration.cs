using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EleosHope.Infrastructure.Persistence.Configurations;

public sealed class ActorConfiguration : IEntityTypeConfiguration<Actor>
{
    public void Configure(EntityTypeBuilder<Actor> builder)
    {
        builder.ToTable("actors");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Ignore(a => a.DomainEvents);

        // SubjectId links to the ASP.NET Core Identity account.
        builder.Property(a => a.SubjectId).HasMaxLength(200).IsRequired();
        builder.HasIndex(a => a.SubjectId).IsUnique();
        builder.Property(a => a.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Role).HasConversion(ActorRoleConversion.Converter).HasMaxLength(32).IsRequired();
        builder.Property(a => a.Organization).HasMaxLength(200);
        builder.Property(a => a.Zone).HasMaxLength(200);
        builder.Property(a => a.ApprovalStatus).HasConversion<string>().HasMaxLength(32)
            .IsRequired().HasDefaultValue(EleosHope.Domain.Identity.Enums.ActorApprovalStatus.Approved);
        builder.Property(a => a.RequestedAt);
        builder.Property(a => a.DecidedAt);
        builder.Property(a => a.DecidedByActorId);
        builder.HasIndex(a => a.ApprovalStatus);
        // On-duty location: exact point, consent and expiry (coordinator-only).
        builder.Property(a => a.DutyLatitude);
        builder.Property(a => a.DutyLongitude);
        builder.Property(a => a.DutyLocationConsentedAt);
        builder.Property(a => a.DutyLocationUpdatedAt);
        builder.Property(a => a.DutyLocationExpiresAt);
        builder.HasIndex(a => a.DutyLocationExpiresAt);
        // Telegram channel: linked chat id + one-time link code hash.
        builder.Property(a => a.TelegramChatId);
        builder.HasIndex(a => a.TelegramChatId).IsUnique()
            .HasFilter("\"TelegramChatId\" IS NOT NULL");
        builder.Property(a => a.TelegramLinkedAt);
        builder.Property(a => a.TelegramLinkCodeHash).HasMaxLength(128);
        builder.HasIndex(a => a.TelegramLinkCodeHash);
        builder.Property(a => a.TelegramLinkCodeExpiresAt);
        builder.Property(a => a.SituationalDashboardConfigJson).HasMaxLength(4000);

        builder.HasMany(a => a.Mandates).WithOne()
            .HasForeignKey("ActorId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.Mandates).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class AgentMandateConfiguration : IEntityTypeConfiguration<AgentMandate>
{
    public void Configure(EntityTypeBuilder<AgentMandate> builder)
    {
        builder.ToTable("agent_mandates");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.AgentName).HasMaxLength(200).IsRequired();
        builder.Ignore(m => m.IsActive);

        // Primitive collection stored as a PostgreSQL text[] in the backing field.
        builder.Property(m => m.Scopes)
            .HasField("_scopes")
            .UsePropertyAccessMode(PropertyAccessMode.Field)
            .HasColumnType("text[]")
            .IsRequired();
    }
}
