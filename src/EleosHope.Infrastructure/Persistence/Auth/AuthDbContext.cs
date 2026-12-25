using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using OpenIddict.EntityFrameworkCore.Models;

namespace EleosHope.Infrastructure.Persistence.Auth;

/// <summary>
/// Identity + OpenIddict + invitations, in the same PostgreSQL database as the
/// domain but in their own schemas (<c>identity</c> and <c>openiddict</c>), so
/// credentials/tokens never mix with domain tables (<c>eleos</c> schema) and
/// each context migrates independently. The existing domain migration is
/// untouched; this context gets its own first migration (see Api README).
/// </summary>
public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public const string IdentitySchema = "identity";
    public const string OpenIddictSchema = "openiddict";

    public DbSet<Invitation> Invitations => Set<Invitation>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(IdentitySchema);
        base.OnModelCreating(builder);

        // OpenIddict applications/authorizations/scopes/tokens.
        builder.UseOpenIddict();
        builder.Entity<OpenIddictEntityFrameworkCoreApplication>()
            .ToTable("Applications", OpenIddictSchema);
        builder.Entity<OpenIddictEntityFrameworkCoreAuthorization>()
            .ToTable("Authorizations", OpenIddictSchema);
        builder.Entity<OpenIddictEntityFrameworkCoreScope>()
            .ToTable("Scopes", OpenIddictSchema);
        builder.Entity<OpenIddictEntityFrameworkCoreToken>()
            .ToTable("Tokens", OpenIddictSchema);

        builder.Entity<Invitation>(invitation =>
        {
            invitation.ToTable("Invitations", IdentitySchema);
            invitation.HasKey(i => i.Id);
            invitation.Property(i => i.TokenHash).HasMaxLength(128).IsRequired();
            invitation.HasIndex(i => i.TokenHash).IsUnique();
            invitation.Property(i => i.Role).HasConversion(ActorRoleConversion.Converter).HasMaxLength(32);
        });
    }
}
