using EleosHope.Domain.Identity.Enums;

namespace EleosHope.Infrastructure.Persistence.Auth;

/// <summary>
/// Single-use invitation to join Eleos Hope. Registration is invitation-only:
/// a coordinator/administrator creates the invitation, the invitee registers
/// with the token, and the role/organization/zone come from the invitation,
/// never from the registration request. Only the token hash is stored.
/// </summary>
public sealed class Invitation
{
    public Guid Id { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    /// <summary>When set, registration must use exactly this email.</summary>
    public string? Email { get; set; }
    public ActorRole Role { get; set; }
    public string? Organization { get; set; }
    public string? Zone { get; set; }
    public Guid CreatedByActorId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public Guid? UsedByUserId { get; set; }

    public bool IsUsable(DateTimeOffset now) => UsedAt is null && ExpiresAt > now;
}
