using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.Events;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Domain.Cases.Aggregates;

/// <summary>Public projection of a case. Contains no exact location by construction.</summary>
public sealed record PublicCaseView(
    Guid CaseId,
    string Area,
    CaseStatus Status,
    UrgencyLevel Urgency,
    int PeopleCount,
    DateTimeOffset ReportedAt);

public sealed class CareCase : AggregateRoot<Guid>
{
    private readonly List<Observation> _observations = [];
    private readonly List<CaseNeed> _needs = [];
    private readonly List<ResourceAtScene> _resourcesAtScene = [];

    // For EF Core materialisation.
    protected CareCase() { }

    private CareCase(
        Guid id,
        Guid reportedByActorId,
        GeoPoint exactLocation,
        PublicLocation publicLocation,
        int peopleCount,
        Urgency urgency,
        Consent consent,
        DateTimeOffset reportedAt) : base(id)
    {
        ReportedByActorId = reportedByActorId;
        ExactLocation = exactLocation;
        PublicLocation = publicLocation;
        PeopleCount = peopleCount;
        Urgency = urgency;
        Consent = consent;
        ReportedAt = reportedAt;
        Status = CaseStatus.Reported;
    }

    public Guid ReportedByActorId { get; private set; }
    /// <summary>Sensitive. Only coordinator / assigned provider may read it (enforced in Api).</summary>
    public GeoPoint ExactLocation { get; private set; } = null!;
    public PublicLocation PublicLocation { get; private set; } = null!;
    public int PeopleCount { get; private set; }
    public Urgency Urgency { get; private set; } = null!;
    public Consent Consent { get; private set; } = null!;
    public CaseStatus Status { get; private set; }
    public DateTimeOffset ReportedAt { get; private set; }
    public string? Outcome { get; private set; }
    public string? ClosureReason { get; private set; }

    public IReadOnlyCollection<Observation> Observations => _observations.AsReadOnly();
    public IReadOnlyCollection<CaseNeed> Needs => _needs.AsReadOnly();
    public IReadOnlyCollection<ResourceAtScene> ResourcesAtScene => _resourcesAtScene.AsReadOnly();

    public static Result<CareCase> Report(
        Guid reportedByActorId,
        GeoPoint exactLocation,
        PublicLocation publicLocation,
        int peopleCount,
        Urgency urgency,
        Consent consent,
        DateTimeOffset reportedAt)
    {
        if (peopleCount < 1)
            return Result.Failure<CareCase>(new Error("case.people_count", "At least one person must be reported."));

        var careCase = new CareCase(
            Guid.NewGuid(), reportedByActorId, exactLocation, publicLocation,
            peopleCount, urgency, consent, reportedAt);
        careCase.Raise(new CaseReported(careCase.Id, reportedByActorId, publicLocation.Area));
        return Result.Success(careCase);
    }

    public Result AddObservation(Guid actorId, DateTimeOffset observedAt, string description)
    {
        if (Status == CaseStatus.Closed)
            return Result.Failure(new Error("case.closed", "A closed case accepts no observations."));
        if (string.IsNullOrWhiteSpace(description))
            return Result.Failure(new Error("case.observation", "Description is required."));
        _observations.Add(new Observation(Guid.NewGuid(), actorId, observedAt, description.Trim()));
        return Result.Success();
    }

    public Result AddNeed(NeedType type, int quantity, string? note = null)
    {
        if (quantity < 1)
            return Result.Failure(new Error("case.need_quantity", "Quantity must be at least 1."));
        _needs.Add(new CaseNeed(Guid.NewGuid(), type, quantity, note));
        return Result.Success();
    }

    public Result AddResourceAtScene(Guid providerActorId, NeedType type, int quantity, string? note = null)
    {
        if (quantity < 1)
            return Result.Failure(new Error("case.resource_quantity", "Quantity must be at least 1."));
        _resourcesAtScene.Add(new ResourceAtScene(Guid.NewGuid(), providerActorId, type, quantity, note));
        return Result.Success();
    }

    /// <summary>Needs not yet covered by resources at scene or commitments.</summary>
    public IReadOnlyCollection<CaseNeed> RemainingNeeds() =>
        _needs.Where(need => !need.IsCovered
            && _resourcesAtScene.Where(r => r.Type == need.Type).Sum(r => r.Quantity) < need.Quantity)
            .ToList().AsReadOnly();

    public void UpdateConsent(Consent consent) => Consent = consent;

    public Result Escalate(string reason)
    {
        if (Status == CaseStatus.Closed)
            return Result.Failure(new Error("case.closed", "A closed case cannot be escalated."));
        if (string.IsNullOrWhiteSpace(reason))
            return Result.Failure(new Error("case.escalation_reason", "Escalation reason is required."));
        Status = CaseStatus.Escalated;
        Raise(new CaseEscalated(Id, reason.Trim()));
        return Result.Success();
    }

    /// <summary>Invariant: a case never closes without an outcome or a closure reason.</summary>
    public Result Close(string? outcome, string? closureReason)
    {
        if (Status == CaseStatus.Closed)
            return Result.Failure(new Error("case.closed", "Case is already closed."));
        if (string.IsNullOrWhiteSpace(outcome) && string.IsNullOrWhiteSpace(closureReason))
            return Result.Failure(new Error("case.closure", "Outcome or closure reason is required to close a case."));

        Outcome = string.IsNullOrWhiteSpace(outcome) ? null : outcome.Trim();
        ClosureReason = string.IsNullOrWhiteSpace(closureReason) ? null : closureReason.Trim();
        Status = CaseStatus.Closed;
        if (Outcome is not null)
            Raise(new OutcomeRecorded(Id, Outcome));
        return Result.Success();
    }

    public PublicCaseView ToPublicView() =>
        new(Id, PublicLocation.Area, Status, Urgency.Level, PeopleCount, ReportedAt);
}
