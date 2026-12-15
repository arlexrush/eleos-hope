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

    private Actor(Guid id, string subjectId, string displayName, ActorRole role, string? organization, string? zone)
        : base(id)
    {
        SubjectId = subjectId;
        DisplayName = displayName;
        Role = role;
        Organization = organization;
        Zone = zone;
    }

    public string SubjectId { get; private set; } = null!;
    public string DisplayName { get; private set; } = null!;
    public ActorRole Role { get; private set; }
    public string? Organization { get; private set; }
    public string? Zone { get; private set; }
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

    public Result<AgentMandate> GrantMandate(string agentName, IEnumerable<string> scopes, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(agentName))
            return Result.Failure<AgentMandate>(new Error("mandate.agent", "Agent name is required."));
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
