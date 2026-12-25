using EleosHope.Domain.Identity.Entities;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Identity.Events;
using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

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

    // On-duty location (Arlex, 2026-12-20): exact position shared only
    // with explicit consent and only while on duty. It expires on its
    // own, StopSharingLocation clears it, and only Eleos_Coordinador
    // ever reads the exact point; public views aggregate by zone.
    public double? DutyLatitude { get; private set; }
    public double? DutyLongitude { get; private set; }
    public DateTimeOffset? DutyLocationConsentedAt { get; private set; }
    public DateTimeOffset? DutyLocationUpdatedAt { get; private set; }
    public DateTimeOffset? DutyLocationExpiresAt { get; private set; }

    public bool IsOnDutyAt(DateTimeOffset now) =>
        DutyLatitude is not null && DutyLongitude is not null
        && DutyLocationExpiresAt is { } expires && expires > now;

    public Result ShareDutyLocation(GeoPoint point, DateTimeOffset now, TimeSpan ttl)
    {
        if (!IsApproved)
            return Result.Failure(new Error(
                "actor.not_approved", "Actor is not active; location cannot be shared."));
        if (ttl <= TimeSpan.Zero || ttl > TimeSpan.FromHours(12))
            return Result.Failure(new Error(
                "actor.duty_ttl", "On-duty location must expire within 12 hours."));
        DutyLatitude = point.Latitude;
        DutyLongitude = point.Longitude;
        DutyLocationConsentedAt ??= now;
        DutyLocationUpdatedAt = now;
        DutyLocationExpiresAt = now + ttl;
        return Result.Success();
    }

    public void StopSharingLocation()
    {
        DutyLatitude = null;
        DutyLongitude = null;
        DutyLocationConsentedAt = null;
        DutyLocationUpdatedAt = null;
        DutyLocationExpiresAt = null;
    }
    // Telegram notification channel (Arlex, 2026-12-20): the actor links
    // their own Telegram chat with a one-time code issued through their
    // agent; only the code hash is stored. The chat id is the delivery
    // address for notices and the identity behind Acepto/No puedo button
    // answers, which are the person's own explicit yes/no.
    public long? TelegramChatId { get; private set; }
    public DateTimeOffset? TelegramLinkedAt { get; private set; }
    public string? TelegramLinkCodeHash { get; private set; }
    public DateTimeOffset? TelegramLinkCodeExpiresAt { get; private set; }
    public bool HasTelegramLinked => TelegramChatId is not null;

    /// <summary>Issues (or replaces) the one-time Telegram link code hash.</summary>
    public Result IssueTelegramLinkCode(string codeHash, DateTimeOffset expiresAt)
    {
        if (!IsApproved)
            return Result.Failure(new Error(
                "actor.not_approved", "Actor is not active; Telegram cannot be linked."));
        if (string.IsNullOrWhiteSpace(codeHash))
            return Result.Failure(new Error(
                "actor.telegram_code", "Link code hash is required."));
        TelegramLinkCodeHash = codeHash;
        TelegramLinkCodeExpiresAt = expiresAt;
        return Result.Success();
    }

    /// <summary>
    /// Completes linking from the bot /start deep link. The code is
    /// single-use: it is cleared here, so a replayed /start never
    /// re-links or moves the chat to another actor.
    /// </summary>
    public Result LinkTelegram(long chatId, DateTimeOffset now)
    {
        if (!IsApproved)
            return Result.Failure(new Error(
                "actor.not_approved", "Actor is not active; Telegram cannot be linked."));
        if (TelegramLinkCodeHash is null
            || TelegramLinkCodeExpiresAt is not { } expires || expires <= now)
            return Result.Failure(new Error(
                "actor.telegram_code_expired",
                "The Telegram link code is missing or expired; ask your agent for a new one."));
        TelegramChatId = chatId;
        TelegramLinkedAt = now;
        TelegramLinkCodeHash = null;
        TelegramLinkCodeExpiresAt = null;
        return Result.Success();
    }

    public void UnlinkTelegram()
    {
        TelegramChatId = null;
        TelegramLinkedAt = null;
        TelegramLinkCodeHash = null;
        TelegramLinkCodeExpiresAt = null;
    }

    // Administrator situational dashboard configuration (Arlex,
    // 2026-12-20): JSON of cards/order/filters the Administrator set
    // through their agent in natural language; /sala renders it.
    // Only meaningful for the Administrator role; null = defaults.
    public string? SituationalDashboardConfigJson { get; private set; }

    public Result SetSituationalDashboardConfig(string? json)
    {
        if (Role != ActorRole.Administrator)
            return Result.Failure(new Error(
                "actor.not_administrator",
                "Only the Administrator configures the situational dashboard."));
        SituationalDashboardConfigJson = string.IsNullOrWhiteSpace(json) ? null : json.Trim();
        return Result.Success();
    }

    public IReadOnlyCollection<AgentMandate> Mandates => _mandates.AsReadOnly();

    public static Result<Actor> Register(
        string subjectId, string displayName, ActorRole role, string? organization = null, string? zone = null)
    {
        if (string.IsNullOrWhiteSpace(subjectId))
            return Result.Failure<Actor>(new Error("actor.subject", "Subject id is required."));
        if (string.IsNullOrWhiteSpace(displayName))
            return Result.Failure<Actor>(new Error("actor.name", "Display name is required."));
        if (!role.IsValidRole())
            return Result.Failure<Actor>(new Error("actor.role", "Unknown actor role."));
        // Invitations issued before the double attribute may still say
        // Monitor or Provider alone: the actor joins with both.
        return Result.Success(new Actor(
            Guid.NewGuid(), subjectId.Trim(), displayName.Trim(), role.Normalize(), organization, zone));
    }

    /// <summary>
    /// Public onboarding (QR): a volunteer joins with both attributes,
    /// monitor and provider, by default (Arlex, 2026-12-19) — there is
    /// no monitor-or-provider choice to make, and nobody self-assigns
    /// Eleos_Coordinador/Administrator here. Active immediately: volunteering
    /// waits for no approval (Arlex, 2026-12-16). The caller creates the
    /// (empty) provider profile and grants the personal-agent mandate
    /// in the same unit of work; abuse is handled by Suspend afterwards.
    /// </summary>
    public static Result<Actor> RegisterVolunteer(
        string subjectId, string displayName,
        string? organization, string? zone, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(subjectId))
            return Result.Failure<Actor>(new Error("actor.subject", "Subject id is required."));
        if (string.IsNullOrWhiteSpace(displayName))
            return Result.Failure<Actor>(new Error("actor.name", "Display name is required."));
        return Result.Success(new Actor(
            Guid.NewGuid(), subjectId.Trim(), displayName.Trim(), ActorRole.Volunteer,
            organization, zone, ActorApprovalStatus.Approved, now));
    }

    /// <summary>
    /// Backfill for accounts registered before the double attribute:
    /// a legacy Monitor-only or Provider-only actor gains both
    /// attributes. Privileged roles are untouched. Returns true when
    /// the role changed, so callers know to persist and to create the
    /// provider profile if it is missing.
    /// </summary>
    public bool EnsureVolunteerAttributes()
    {
        var normalized = Role.Normalize();
        if (normalized == Role)
            return false;
        Role = normalized;
        return true;
    }

    /// <summary>
    /// Eleos_Coordinador action after the fact: suspend an active actor on
    /// abuse. Revokes every active mandate, so tokens lose all Eleos
    /// scopes at the next authorize/refresh intersection.
    /// </summary>
    public Result Suspend(Guid decidedByActorId, DateTimeOffset now)
    {
        if (ApprovalStatus != ActorApprovalStatus.Approved)
            return Result.Failure(new Error(
                "actor.not_active", "Only an active actor can be suspended."));
        ApprovalStatus = ActorApprovalStatus.Suspended;
        DecidedByActorId = decidedByActorId;
        DecidedAt = now;
        foreach (var mandate in _mandates.Where(m => m.IsActive))
            mandate.Revoke(now);
        StopSharingLocation();
        // A suspended actor receives no notices and cannot answer by
        // button: drop the Telegram link and any pending code.
        UnlinkTelegram();
        return Result.Success();
    }

    /// <summary>
    /// Undo a suspension (or rescue a legacy Pending/Rejected row from
    /// the old approval flow). The caller grants a fresh mandate.
    /// </summary>
    public Result Reactivate(Guid decidedByActorId, DateTimeOffset now)
    {
        if (ApprovalStatus == ActorApprovalStatus.Approved)
            return Result.Failure(new Error(
                "actor.already_active", "Actor is already active."));
        ApprovalStatus = ActorApprovalStatus.Approved;
        DecidedByActorId = decidedByActorId;
        DecidedAt = now;
        return Result.Success();
    }

    public Result<AgentMandate> GrantMandate(string agentName, IEnumerable<string> scopes, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(agentName))
            return Result.Failure<AgentMandate>(new Error("mandate.agent", "Agent name is required."));
        // Invariant: no operative mandate while suspended/not active.
        if (!IsApproved)
            return Result.Failure<AgentMandate>(new Error(
                "actor.not_approved", "Actor is not active; no mandate can be granted."));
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
