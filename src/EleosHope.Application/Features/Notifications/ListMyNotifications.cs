using System.Text.Json;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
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
    bool IsRead);

public sealed record ListMyNotificationsResponse(
    int UnreadCount, IReadOnlyList<NotificationItem> Notifications);

/// <summary>
/// The actor's own inbox: commitment proposals for providers (with the
/// commitment id and legs needed to accept/decline) and logistics
/// confirmations for monitors. Only ever the caller's own notices;
/// public area only, never an exact location.
/// </summary>
public sealed class ListMyNotificationsHandler(
    INotificationInbox inbox,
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
        var notices = await inbox.ListForActorAsync(
            current.ActorId, query.IncludeRead, limit, cancellationToken);
        var items = notices.Select(n => new NotificationItem(
            n.Id, n.Kind, n.CaseId, n.CommitmentId, n.PublicArea, n.Summary,
            n.ReservedQuantity, n.ExpiresAt, ParseLegs(n.LegsJson),
            n.CreatedAt, n.IsRead)).ToList();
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
