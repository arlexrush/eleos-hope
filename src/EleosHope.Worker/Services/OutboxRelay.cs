using System.Text.Json;
using System.Text.Json.Serialization;
using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using Microsoft.Extensions.Options;
using Wolverine;

namespace EleosHope.Worker.Services;

/// <summary>
/// Transactional outbox relay: polls the outbox through
/// <see cref="IOutboxStore"/>, publishes each integration event to RabbitMQ
/// through Wolverine and lets the store mark the row processed inside the
/// same transaction. The relay only orchestrates (deserialize, publish,
/// backoff); all persistence details (SKIP LOCKED, attempts, parking) live
/// behind the port in Infrastructure. Publish failures roll back and retry
/// with exponential backoff + jitter: at-least-once delivery, and the
/// consumers' inbox absorbs duplicates. Poison rows (unknown type /
/// unparsable payload, or past <see cref="WorkerOptions.OutboxMaxAttempts"/>
/// failures) are parked with the error recorded, never blocking the queue.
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
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
        var bus = scope.ServiceProvider.GetRequiredService<IMessageBus>();

        var published = 0;
        for (var i = 0; i < Math.Max(1, options.Value.OutboxBatchSize); i++)
        {
            var taken = await outbox.ProcessNextAsync(
                envelope => PublishAsync(bus, envelope),
                Math.Max(1, options.Value.OutboxMaxAttempts),
                cancellationToken);
            if (!taken)
                break;
            published++;
        }
        return published;
    }

    private async Task<OutboxDecision> PublishAsync(IMessageBus bus, OutboxEnvelope envelope)
    {
        var integrationEvent = TryDeserialize(envelope, out var error);
        if (integrationEvent is null)
        {
            // Poison row: park it after recording why, never block the rest.
            logger.LogError("Outbox row {OutboxId} parked: {Error}", envelope.Id, error);
            return OutboxDecision.Parked(error!);
        }

        await bus.PublishAsync(integrationEvent);
        logger.LogInformation("Relayed {EventType} {EventId} to RabbitMQ.",
            integrationEvent.GetType().Name, integrationEvent.EventId);
        return OutboxDecision.Published();
    }

    private static IIntegrationEvent? TryDeserialize(OutboxEnvelope envelope, out string? error)
    {
        error = null;
        var type = Type.GetType(envelope.Type);
        if (type is null || !typeof(IIntegrationEvent).IsAssignableFrom(type))
        {
            error = $"Unknown integration event type '{envelope.Type}'.";
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize(envelope.Payload, type, JsonOptions) as IIntegrationEvent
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
        var jitter = Random.Shared.NextDouble() * 0.5 + 0.75; // 0.75x-1.25x
        return TimeSpan.FromSeconds(seconds * jitter);
    }
}
