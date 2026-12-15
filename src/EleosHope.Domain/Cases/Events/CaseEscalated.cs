using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Events;

public sealed record CaseEscalated(Guid CaseId, string Reason) : DomainEvent;
