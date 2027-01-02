using EleosHope.Domain.Alerts.Aggregates;
using EleosHope.Domain.Audit.Aggregates;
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
    public DbSet<ConfirmationAuditEntry> ConfirmationAuditEntries => Set<ConfirmationAuditEntry>();
    public DbSet<CaseUnificationAuditEntry> CaseUnificationAuditEntries => Set<CaseUnificationAuditEntry>();
    public DbSet<ConsoleEmbedPass> ConsoleEmbedPasses => Set<ConsoleEmbedPass>();
    public DbSet<ExternalPredictionAlert> ExternalPredictionAlerts => Set<ExternalPredictionAlert>();
    public DbSet<PatternDialogueRecord> PatternDialogueRecords => Set<PatternDialogueRecord>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    // Audit entries are append-only (Arlex, 2026-12-29): refuse any
    // update or delete at the application layer too. The migration's
    // PostgreSQL trigger enforces the same at the database itself, so
    // even raw SQL from the application role cannot rewrite history.
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardAuditEntries();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardAuditEntries();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void GuardAuditEntries()
    {
        var tampered = ChangeTracker.Entries<ConfirmationAuditEntry>()
                .Any(e => e.State is EntityState.Modified or EntityState.Deleted)
            || ChangeTracker.Entries<CaseUnificationAuditEntry>()
                .Any(e => e.State is EntityState.Modified or EntityState.Deleted)
            || ChangeTracker.Entries<PatternDialogueRecord>()
                .Any(e => e.State is EntityState.Modified or EntityState.Deleted);
        if (tampered)
            throw new InvalidOperationException(
                "Audit entries are append-only and cannot be modified or deleted.");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.HasPostgresExtension("postgis");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(EleosHopeDbContext).Assembly);
    }
}
