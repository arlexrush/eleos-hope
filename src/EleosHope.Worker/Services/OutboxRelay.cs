using System.Text.Json;
using System.Text.Json.Serialization;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Wolverine;

namespace EleosHope.Worker.Services;

/// <summary>
/// Transactional outbox relay: polls unprocessed <c>outbox_messages</c> rows,
/// publishes each integration event to RabbitMQ through Wolverine and marks
/// the row processed, all inside one database transaction per row
/// (<c>FOR UPDATE SKIP LOCKED</c>, so several workers can run safely).
/// If publishing fails the transaction rolls back and the row is retried on a
/// later poll with exponential backoff + jitter: at-least-once delivery, and
/// the consumers' inbox absorbs duplicates. Rows that keep failing past
/// <see cref="WorkerOptions.OutboxMaxAttempts"/> (or whose type/payload no
/// longer deserializes) are parked as processed with the error recorded, so
/// one poison row never blocks the queue.
/// </summary>
public sealed class OutboxRelay(
    IServiceScopeFactory scopeFactory,
    IOptions<WorkerOptions> options,
    ILogger<OutboxRelay> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await RelayBatchAsync(stoppingToken);
                failures = 0;
                if (published == 0)
                    await Task.Delay(
                        TimeSpan.FromSeconds(Math.Max(1, options.Value.OutboxPollSeconds)), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                failures++;
                var backoff = Backoff(failures);
                logger.LogWarning(ex,
                    "Outbox relay failed (attempt {Failures}); retrying in {Backoff}.", failures, backoff);
                await Task.Delay(backoff, stoppingToken);
            }
        }
    }

    private async Task<int> RelayBatchAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EleosHopeDbContext>();
        var bus = scope.ServiceProvider.GetRequiredService<IMessageBus>();

        var published = 0;
        for (var i = 0; i < Math.Max(1, options.Value.OutboxBatchSize); i++)
        {
            if (!await RelayOneAsync(db, bus, cancellationToken))
                break;
            published++;
        }
        return published;
    }

    /// <returns>True if a row was taken (published or parked), false if none pending.</returns>
    private async Task<bool> RelayOneAsync(
        EleosHopeDbContext db, IMessageBus bus, CancellationToken cancellationToken)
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
        var integrationEvent = TryDeserialize(row, out var error);
        if (integrationEvent is null)
        {
            // Poison row: park it after recording why, never block the rest.
            row.Error = error;
            row.ProcessedAt = DateTimeOffset.UtcNow;
            logger.LogError("Outbox row {OutboxId} parked: {Error}", row.Id, error);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }

        try
        {
            await bus.PublishAsync(integrationEvent);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            await RecordFailureAsync(row.Id, ex, cancellationToken);
            throw; // Backoff in the poll loop; the row stays unprocessed.
        }

        row.ProcessedAt = DateTimeOffset.UtcNow;
        row.Error = null;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogDebug("Relayed {EventType} {EventId} to RabbitMQ.",
            integrationEvent.GetType().Name, integrationEvent.EventId);
        return true;
    }

    private async Task RecordFailureAsync(Guid outboxId, Exception failure, CancellationToken cancellationToken)
    {
        // Separate scope/transaction: the relay transaction was rolled back.
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EleosHopeDbContext>();
        var row = await db.OutboxMessages.FirstOrDefaultAsync(m => m.Id == outboxId, cancellationToken);
        if (row is null || row.ProcessedAt is not null)
            return;
        row.Attempts++;
        row.Error = failure.Message;
        if (row.Attempts >= Math.Max(1, options.Value.OutboxMaxAttempts))
        {
            row.ProcessedAt = DateTimeOffset.UtcNow;
            logger.LogError(failure,
                "Outbox row {OutboxId} parked after {Attempts} attempts.", row.Id, row.Attempts);
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private static IIntegrationEvent? TryDeserialize(OutboxMessage row, out string? error)
    {
        error = null;
        var type = Type.GetType(row.Type);
        if (type is null || !typeof(IIntegrationEvent).IsAssignableFrom(type))
        {
            error = $"Unknown integration event type '{row.Type}'.";
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize(row.Payload, type, JsonOptions) as IIntegrationEvent
                   ?? throw new JsonException("Payload deserialized to null.");
        }
        catch (JsonException ex)
        {
            error = $"Unparsable payload: {ex.Message}";
            return null;
        }
    }

    private static TimeSpan Backoff(int failures)
    {
        var seconds = Math.Min(60, Math.Pow(2, Math.Min(failures, 6)));
        var jitter = Random.Shared.NextDouble() * 0.5 + 0.75; // 0.75x–1.25x
        return TimeSpan.FromSeconds(seconds * jitter);
    }
}
