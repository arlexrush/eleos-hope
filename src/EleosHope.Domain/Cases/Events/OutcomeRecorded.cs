using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Events;

public sealed record OutcomeRecorded(Guid CaseId, string Outcome) : DomainEvent;
