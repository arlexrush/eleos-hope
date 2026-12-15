using EleosHope.Application.Abstractions;
using EleosHope.Domain.SharedKernel.Abstractions;

namespace EleosHope.Infrastructure.Persistence;

/// <summary>
/// One SaveChanges = one transaction: aggregate changes and outbox rows
/// (added by <see cref="Messaging.OutboxEventPublisher"/>) commit together.
/// </summary>
public sealed class EfUnitOfWork(EleosHopeDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await db.SaveChangesAsync(cancellationToken);

        foreach (var entry in db.ChangeTracker.Entries<IAggregateRoot<Guid>>())
            entry.Entity.ClearDomainEvents();
    }
}
