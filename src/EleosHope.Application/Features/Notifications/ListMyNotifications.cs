using System.Text.Json;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Notifications.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Notifications;

public sealed record ListMyNotificationsQuery(bool IncludeRead = false, int Limit = 20);

public sealed record NotificationLeg(Guid OwnerActorId, string Description, DateTimeOffset DueAt);

public sealed record NotificationItem(
    Guid NotificationId,
    NotificationKind Kind,
    Guid? CaseId,
    Guid? CommitmentId,
    string PublicArea,
    string Summary,
    int? ReservedQuantity,
    DateTimeOffset? ExpiresAt,
    IReadOnlyList<NotificationLeg> Legs,
    DateTimeOffset CreatedAt,
    bool IsRead,
    // Live state of the commitment this notice announces, when it
    // still exists: a proposal notice is actionable only while this
    // is Proposed and unexpired.
    CommitmentStatus? CommitmentStatus = null);

public sealed record ListMyNotificationsResponse(
    int UnreadCount, IReadOnlyList<NotificationItem> Notifications);

/// <summary>
/// The actor's own inbox: commitment proposals for providers (with the
/// commitment id and legs needed to accept/decline) and logistics
/// confirmations for monitors. Only ever the caller's own notices;
/// public area only, never an exact location.
///
/// A proposal notice stops being actionable the moment its commitment
/// is no longer Proposed (expired, declined, accepted, or withdrawn
/// as covered/duplicated): the default list hides those dead
/// proposals instead of showing them next to the live re-proposal
/// (real failure 2026-12-31: two Benimàmet proposals, one already
/// dead). IncludeRead keeps them as history, each carrying the
/// commitment's live state so the agent can explain it honestly.
/// </summary>
public sealed class ListMyNotificationsHandler(
    INotificationInbox inbox,
    ICommitmentRepository commitments,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<ListMyNotificationsResponse>> HandleAsync(
        ListMyNotificationsQuery query, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CommitmentsRespond,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<ListMyNotificationsResponse>(authorized.Error);

        var limit = Math.Clamp(query.Limit, 1, 50);
        // Over-fetch when hiding dead proposals, so they cannot crowd
        // live notices out of the requested page.
        var notices = await inbox.ListForActorAsync(
            current.ActorId, query.IncludeRead,
            query.IncludeRead ? limit : 50, cancellationToken);
        var now = clock.UtcNow;
        var items = new List<NotificationItem>();
        foreach (var notice in notices)
        {
            var commitment = notice.CommitmentId is { } commitmentId
                ? await commitments.GetByIdAsync(commitmentId, cancellationToken)
                : null;
            var isProposal = notice.Kind is NotificationKind.CommitmentProposed
                or NotificationKind.ReporterOwnOfferProposed;
            var deadProposal = isProposal && commitment is not null
                && (commitment.Status != CommitmentStatus.Proposed
                    || commitment.ExpiresAt <= now);
            if (deadProposal && !query.IncludeRead)
                continue;
            items.Add(new NotificationItem(
                notice.Id, notice.Kind, notice.CaseId, notice.CommitmentId,
                notice.PublicArea, notice.Summary, notice.ReservedQuantity,
                notice.ExpiresAt, ParseLegs(notice.LegsJson), notice.CreatedAt,
                notice.IsRead, commitment?.Status));
            if (items.Count >= limit)
                break;
        }
        return Result.Success(new ListMyNotificationsResponse(
            items.Count(i => !i.IsRead), items));
    }

    private static IReadOnlyList<NotificationLeg> ParseLegs(string? legsJson)
    {
        if (string.IsNullOrWhiteSpace(legsJson))
            return [];
        try
        {
            return JsonSerializer.Deserialize<List<NotificationLeg>>(
                legsJson, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

public sealed record MarkNotificationsReadCommand(IReadOnlyList<Guid> NotificationIds);

/// <summary>Marks the caller's own notices read once relayed to the person.</summary>
public sealed class MarkNotificationsReadHandler(
    INotificationInbox inbox,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<int>> HandleAsync(
        MarkNotificationsReadCommand command, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CommitmentsRespond,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<int>(authorized.Error);

        var changed = await inbox.MarkReadAsync(
            current.ActorId, command.NotificationIds, clock.UtcNow, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(changed);
    }
}
