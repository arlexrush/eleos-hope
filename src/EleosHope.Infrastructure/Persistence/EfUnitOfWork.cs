using EleosHope.Application.Abstractions;
using EleosHope.Domain.SharedKernel.Abstractions;
using Microsoft.EntityFrameworkCore;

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

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<Task<T>> work, CancellationToken cancellationToken = default)
    {
        // Already inside a caller-owned transaction: just join it.
        if (db.Database.CurrentTransaction is not null)
            return await work();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await work();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
