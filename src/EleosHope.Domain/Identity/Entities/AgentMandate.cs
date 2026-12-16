using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Identity.Entities;

/// <summary>What an actor authorises their personal agent to do in Eleos, and until when.</summary>
public sealed class AgentMandate : Entity<Guid>
{
    // List, not HashSet: EF Core primitive collections must be arrays or
    // ordered lists. Non-readonly so EF can assign the materialised value.
    private List<string> _scopes = [];

    // For EF Core materialisation.
    private AgentMandate() { }

    internal AgentMandate(Guid id, string agentName, IEnumerable<string> scopes, DateTimeOffset grantedAt)
        : base(id)
    {
        AgentName = agentName;
        _scopes = [.. scopes.Distinct(StringComparer.Ordinal)];
        GrantedAt = grantedAt;
    }

    public string AgentName { get; private set; } = null!;
    public IReadOnlyCollection<string> Scopes => _scopes;
    public DateTimeOffset GrantedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsActive => RevokedAt is null;
    public bool Allows(string scope) => IsActive && _scopes.Contains(scope);

    internal void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
