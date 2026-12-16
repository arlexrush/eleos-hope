using EleosHope.Domain.Identity.Entities;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Identity.Events;
using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Domain.Identity.Aggregates;

/// <summary>
/// Domain actor of the network. Linked to the ASP.NET Core Identity account by
/// <see cref="SubjectId"/>; credentials and tokens live outside the domain.
/// </summary>
public sealed class Actor : AggregateRoot<Guid>
{
    private readonly List<AgentMandate> _mandates = [];

    // For EF Core materialisation.
    private Actor() { }

    private Actor(Guid id, string subjectId, string displayName, ActorRole role, string? organization, string? zone,
        ActorApprovalStatus approvalStatus = ActorApprovalStatus.Approved, DateTimeOffset? requestedAt = null)
        : base(id)
    {
        SubjectId = subjectId;
        DisplayName = displayName;
        Role = role;
        Organization = organization;
        Zone = zone;
        ApprovalStatus = approvalStatus;
        RequestedAt = requestedAt;
    }

    public string SubjectId { get; private set; } = null!;
    public string DisplayName { get; private set; } = null!;
    public ActorRole Role { get; private set; }
    public string? Organization { get; private set; }
    public string? Zone { get; private set; }
    public ActorApprovalStatus ApprovalStatus { get; private set; } = ActorApprovalStatus.Approved;
    public DateTimeOffset? RequestedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public Guid? DecidedByActorId { get; private set; }
    public bool IsApproved => ApprovalStatus == ActorApprovalStatus.Approved;
    public IReadOnlyCollection<AgentMandate> Mandates => _mandates.AsReadOnly();

    public static Result<Actor> Register(
        string subjectId, string displayName, ActorRole role, string? organization = null, string? zone = null)
    {
        if (string.IsNullOrWhiteSpace(subjectId))
            return Result.Failure<Actor>(new Error("actor.subject", "Subject id is required."));
        if (string.IsNullOrWhiteSpace(displayName))
            return Result.Failure<Actor>(new Error("actor.name", "Display name is required."));
        if (!Enum.IsDefined(role))
            return Result.Failure<Actor>(new Error("actor.role", "Unknown actor role."));
        return Result.Success(new Actor(
            Guid.NewGuid(), subjectId.Trim(), displayName.Trim(), role, organization, zone));
    }

    /// <summary>
    /// Public onboarding (QR): the person asks to join as Monitor or
    /// Provider. No mandate is granted here; a coordinator must approve
    /// first, so the account carries no operative scopes meanwhile.
    /// </summary>
    public static Result<Actor> RegisterApplicant(
        string subjectId, string displayName, ActorRole requestedRole,
        string? organization, string? zone, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(subjectId))
            return Result.Failure<Actor>(new Error("actor.subject", "Subject id is required."));
        if (string.IsNullOrWhiteSpace(displayName))
            return Result.Failure<Actor>(new Error("actor.name", "Display name is required."));
        if (requestedRole is not (ActorRole.Monitor or ActorRole.Provider))
            return Result.Failure<Actor>(new Error(
                "actor.role", "Applicants can only request Monitor or Provider."));
        return Result.Success(new Actor(
            Guid.NewGuid(), subjectId.Trim(), displayName.Trim(), requestedRole,
            organization, zone, ActorApprovalStatus.Pending, now));
    }

    public Result Approve(Guid decidedByActorId, DateTimeOffset now)
    {
        if (ApprovalStatus != ActorApprovalStatus.Pending)
            return Result.Failure(new Error(
                "actor.not_pending", "Only a pending applicant can be approved."));
        ApprovalStatus = ActorApprovalStatus.Approved;
        DecidedByActorId = decidedByActorId;
        DecidedAt = now;
        return Result.Success();
    }

    public Result Reject(Guid decidedByActorId, DateTimeOffset now)
    {
        if (ApprovalStatus != ActorApprovalStatus.Pending)
            return Result.Failure(new Error(
                "actor.not_pending", "Only a pending applicant can be rejected."));
        ApprovalStatus = ActorApprovalStatus.Rejected;
        DecidedByActorId = decidedByActorId;
        DecidedAt = now;
        foreach (var mandate in _mandates.Where(m => m.IsActive))
            mandate.Revoke(now);
        return Result.Success();
    }

    public Result<AgentMandate> GrantMandate(string agentName, IEnumerable<string> scopes, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(agentName))
            return Result.Failure<AgentMandate>(new Error("mandate.agent", "Agent name is required."));
        // Invariant: no operative mandate before coordinator approval.
        if (!IsApproved)
            return Result.Failure<AgentMandate>(new Error(
                "actor.not_approved", "Actor is not approved; no mandate can be granted."));
        // One active mandate per agent: a new grant replaces the previous one.
        foreach (var existing in _mandates.Where(m => m.IsActive && m.AgentName == agentName))
            existing.Revoke(now);
        var mandate = new AgentMandate(Guid.NewGuid(), agentName.Trim(), scopes, now);
        _mandates.Add(mandate);
        Raise(new MandateGranted(Id, mandate.Id, mandate.AgentName));
        return Result.Success(mandate);
    }

    public Result RevokeMandate(Guid mandateId, DateTimeOffset now)
    {
        var mandate = _mandates.FirstOrDefault(m => m.Id == mandateId);
        if (mandate is null)
            return Result.Failure(new Error("mandate.not_found", "Mandate not found."));
        mandate.Revoke(now);
        return Result.Success();
    }
}
