using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Identity.Entities;

/// <summary>What an actor authorises their personal agent to do in Eleos, and until when.</summary>
public sealed class AgentMandate : Entity<Guid>
{
    private readonly HashSet<string> _scopes;

    internal AgentMandate(Guid id, string agentName, IEnumerable<string> scopes, DateTimeOffset grantedAt)
        : base(id)
    {
        AgentName = agentName;
        _scopes = [.. scopes];
        GrantedAt = grantedAt;
    }

    public string AgentName { get; }
    public IReadOnlyCollection<string> Scopes => _scopes;
    public DateTimeOffset GrantedAt { get; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsActive => RevokedAt is null;
    public bool Allows(string scope) => IsActive && _scopes.Contains(scope);

    internal void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
