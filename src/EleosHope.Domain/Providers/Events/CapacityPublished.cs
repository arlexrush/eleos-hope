using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Providers.Events;

public sealed record CapacityPublished(Guid ProviderId, Guid OfferId, ResourceType Resource, int Available)
    : DomainEvent;
