using EleosHope.Domain.Notifications.Aggregates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EleosHope.Infrastructure.Persistence.Configurations;

public sealed class ActorNotificationConfiguration : IEntityTypeConfiguration<ActorNotification>
{
    public void Configure(EntityTypeBuilder<ActorNotification> builder)
    {
        builder.ToTable("actor_notifications");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.Ignore(n => n.DomainEvents);
        builder.Ignore(n => n.IsRead);

        // One notice per source event: redelivery can never duplicate it.
        builder.HasIndex(n => n.SourceEventId).IsUnique();
        // One notice per commitment and kind, enforced by the
        // database (2026-12-31): the inbox dedupe was check-then-
        // insert, and a recovery re-emission carries a fresh event
        // id, so two concurrent deliveries could both pass the check
        // and insert. The index makes the second insert fail instead.
        builder.HasIndex(n => new { n.CommitmentId, n.Kind })
            .IsUnique()
            .HasFilter("\"CommitmentId\" IS NOT NULL");
        builder.HasIndex(n => new { n.RecipientActorId, n.ReadAt, n.CreatedAt });
        // 64, not 32: FamilyMemberVerificationRequested is 33
        // characters; the question notice could not be persisted
        // and never reached any channel (Copilot PR #79).
        builder.Property(n => n.Kind).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(n => n.PublicArea).HasMaxLength(200).IsRequired();
        builder.Property(n => n.Summary).HasMaxLength(1000).IsRequired();
        builder.Property(n => n.LegsJson).HasColumnType("jsonb");
    }
}
