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
        builder.HasIndex(n => new { n.RecipientActorId, n.ReadAt, n.CreatedAt });
        builder.Property(n => n.Kind).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(n => n.PublicArea).HasMaxLength(200).IsRequired();
        builder.Property(n => n.Summary).HasMaxLength(1000).IsRequired();
        builder.Property(n => n.LegsJson).HasColumnType("jsonb");
    }
}
