using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Identity.Events;

public sealed record MandateGranted(Guid ActorId, Guid MandateId, string AgentName) : DomainEvent;
