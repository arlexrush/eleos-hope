using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.Events;

// Data-minimal: no exact location travels in integration events.
public sealed record CaseReported(Guid CaseId, Guid ReportedByActorId, string PublicArea) : DomainEvent;
