using System.Text.Json;
using System.Text.Json.Serialization;
using EleosHope.Application.Abstractions;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Infrastructure.Persistence;

namespace EleosHope.Infrastructure.Messaging;

/// <summary>
/// Transactional outbox publisher. It only stages the row in the DbContext;
/// the handler must publish <b>before</b> IUnitOfWork.SaveChangesAsync so the
/// event commits in the same transaction as the aggregate change. Dispatch to
/// Wolverine/RabbitMQ is the Worker's job, reading unprocessed rows.
/// </summary>
public sealed class OutboxEventPublisher(EleosHopeDbContext db) : IEventPublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        var type = integrationEvent.GetType();
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = integrationEvent.EventId,
            Type = $"{type.FullName}, {type.Assembly.GetName().Name}",
            Payload = JsonSerializer.Serialize(integrationEvent, type, JsonOptions),
            OccurredAt = integrationEvent.OccurredAt
        });
        return Task.CompletedTask;
    }
}
