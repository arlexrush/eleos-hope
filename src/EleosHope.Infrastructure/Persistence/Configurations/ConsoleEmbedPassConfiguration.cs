using EleosHope.Domain.Identity.Aggregates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EleosHope.Infrastructure.Persistence.Configurations;

/// <summary>
/// One-time console embed passes (Arlex, 2026-12-31). Only the
/// SHA-256 hash is stored, unique; the row audits issuance and the
/// single redemption. Expired/redeemed rows are kept for audit.
/// </summary>
public sealed class ConsoleEmbedPassConfiguration
    : IEntityTypeConfiguration<ConsoleEmbedPass>
{
    public void Configure(EntityTypeBuilder<ConsoleEmbedPass> builder)
    {
        builder.ToTable("console_embed_passes");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Ignore(p => p.DomainEvents);

        builder.Property(p => p.TokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(p => p.TokenHash).IsUnique();
        builder.HasIndex(p => new { p.ActorId, p.IssuedAt });
        builder.Property(p => p.IssuedAt).IsRequired();
        builder.Property(p => p.ExpiresAt).IsRequired();
    }
}
