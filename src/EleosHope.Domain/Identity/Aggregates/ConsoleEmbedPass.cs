using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Identity.Aggregates;

/// <summary>
/// One-time pass that lets the Eleos-served console keep its session
/// inside the agent's environment (Arlex, 2026-12-31: frontend served
/// by Eleos, session surviving the embed through a temporary
/// single-use pass tied to the owner's mandate, top-level link when
/// the platform cannot embed).
///
/// The agent — already authenticated by its OAuth mandate — asks for
/// a pass and presents <c>/consola?pase=…</c> embedded; the console
/// redeems it once inside the frame for an embed session cookie.
/// Only the SHA-256 hash is stored, never the pass itself; the URL
/// carries the pass and nothing else — no name, email or account id.
/// Short expiry (minutes), exactly one redemption, and this row is
/// the audit trail: who it was issued for, under which mandate, when
/// it was issued, when it expires and when it was redeemed. A pass
/// whose mandate is revoked is worthless: the embed session checks
/// the mandate on every request.
/// </summary>
public sealed class ConsoleEmbedPass : AggregateRoot<Guid>
{
    /// <summary>How long an unredeemed pass stays valid.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    // For EF Core materialisation.
    private ConsoleEmbedPass() { }

    private ConsoleEmbedPass(
        Guid id, string tokenHash, Guid actorId, Guid mandateId,
        DateTimeOffset issuedAt, DateTimeOffset expiresAt)
        : base(id)
    {
        TokenHash = tokenHash;
        ActorId = actorId;
        MandateId = mandateId;
        IssuedAt = issuedAt;
        ExpiresAt = expiresAt;
    }

    /// <summary>SHA-256 of the pass, hex. The pass itself is never stored.</summary>
    public string TokenHash { get; private set; } = null!;
    public Guid ActorId { get; private set; }
    /// <summary>The owner's mandate this pass is tied to.</summary>
    public Guid MandateId { get; private set; }
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    /// <summary>Set exactly once, at redemption; null while unused.</summary>
    public DateTimeOffset? RedeemedAt { get; private set; }

    public static ConsoleEmbedPass Issue(
        string tokenHash, Guid actorId, Guid mandateId, DateTimeOffset now) =>
        new(Guid.NewGuid(), tokenHash, actorId, mandateId, now, now + Lifetime);

    public bool IsRedeemableAt(DateTimeOffset now) =>
        RedeemedAt is null && now < ExpiresAt;

    /// <summary>Marks the single redemption. False when already used
    /// or expired — a pass never works twice.</summary>
    public bool TryRedeem(DateTimeOffset now)
    {
        if (!IsRedeemableAt(now))
            return false;
        RedeemedAt = now;
        return true;
    }
}
