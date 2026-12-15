using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Coordination.Events;

public sealed record CommitmentExpired(Guid CommitmentId, Guid CaseId, Guid ProviderId) : DomainEvent;
