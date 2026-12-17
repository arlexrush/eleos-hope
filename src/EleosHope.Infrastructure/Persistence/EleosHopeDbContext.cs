using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Domain.Providers.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace EleosHope.Infrastructure.Persistence;

/// <summary>
/// Single DbContext for the modular monolith. All tables live in the
/// <c>eleos</c> schema so Identity/OpenIddict schemas can coexist later.
/// </summary>
public sealed class EleosHopeDbContext(DbContextOptions<EleosHopeDbContext> options)
    : DbContext(options)
{
    public const string Schema = "eleos";

    public DbSet<CareCase> CareCases => Set<CareCase>();
    public DbSet<Provider> Providers => Set<Provider>();
    public DbSet<Commitment> Commitments => Set<Commitment>();
    public DbSet<Actor> Actors => Set<Actor>();
    public DbSet<ActorNotification> ActorNotifications => Set<ActorNotification>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.HasPostgresExtension("postgis");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(EleosHopeDbContext).Assembly);
    }
}
