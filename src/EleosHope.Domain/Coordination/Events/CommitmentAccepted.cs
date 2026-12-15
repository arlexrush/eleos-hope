using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Coordination.Events;

public sealed record CommitmentAccepted(Guid CommitmentId, Guid CaseId, Guid ProviderId) : DomainEvent;
