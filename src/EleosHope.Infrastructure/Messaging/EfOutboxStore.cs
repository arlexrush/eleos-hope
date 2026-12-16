using EleosHope.Application.Abstractions;
using EleosHope.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EleosHope.Infrastructure.Messaging;

/// <summary>
/// EF Core implementation of <see cref="IOutboxStore"/> over
/// <c>eleos.outbox_messages</c>: one transaction per row
/// (<c>FOR UPDATE SKIP LOCKED</c>, so several workers can run safely).
/// Publishing happens inside the transaction; a publish failure rolls
/// back and is recorded in a separate scope/transaction.
/// </summary>
public sealed class EfOutboxStore(
    EleosHopeDbContext db,
    IServiceScopeFactory scopeFactory,
    IClock clock) : IOutboxStore
{
    public async Task<bool> ProcessNextAsync(
        Func<OutboxEnvelope, Task<OutboxDecision>> publish,
        int maxAttempts,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Column names are EF Core defaults (PascalCase, quoted); schema eleos.
        var row = await db.OutboxMessages
            .FromSqlRaw(
                """SELECT * FROM eleos.outbox_messages WHERE "ProcessedAt" IS NULL ORDER BY "OccurredAt" LIMIT 1 FOR UPDATE SKIP LOCKED""")
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        row.Attempts++;
        OutboxDecision decision;
        try
        {
            decision = await publish(new OutboxEnvelope(row.Id, row.Type, row.Payload, row.Attempts));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            await RecordFailureAsync(row.Id, ex, maxAttempts, cancellationToken);
            throw; // Backoff in the poll loop; the row stays unprocessed.
        }

        row.ProcessedAt = clock.UtcNow;
        row.Error = decision.Kind == OutboxDecisionKind.Parked ? decision.Error : null;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task RecordFailureAsync(
        Guid outboxId, Exception failure, int maxAttempts, CancellationToken cancellationToken)
    {
        // Separate scope/transaction: the relay transaction was rolled back.
        using var scope = scopeFactory.CreateScope();
        var failureDb = scope.ServiceProvider.GetRequiredService<EleosHopeDbContext>();
        var row = await failureDb.OutboxMessages
            .FirstOrDefaultAsync(m => m.Id == outboxId, cancellationToken);
        if (row is null || row.ProcessedAt is not null)
            return;
        row.Attempts++;
        row.Error = failure.Message;
        if (row.Attempts >= Math.Max(1, maxAttempts))
            row.ProcessedAt = clock.UtcNow; // Parked; relay logs the decision.
        await failureDb.SaveChangesAsync(cancellationToken);
    }
}
