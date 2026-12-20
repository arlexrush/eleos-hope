using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Features.Presence;

/// <summary>
/// On-duty geolocation (Arlex, 2026-12-20). A volunteer shares their
/// exact position only with explicit consent and only while on duty;
/// it expires on its own and can be withdrawn at any moment. The exact
/// point is readable only by Eleos_Coordinador (the coordinating
/// software); any public view aggregates by zone and never shows it.
/// </summary>
public sealed record UpdateMyLocationCommand(
    double Latitude, double Longitude, bool Consent, int TtlMinutes = 120);

public sealed record DutyLocationStatus(
    bool Sharing, DateTimeOffset? UpdatedAt, DateTimeOffset? ExpiresAt);

public sealed class UpdateMyLocationHandler(
    IActorRepository actors,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<DutyLocationStatus>> HandleAsync(
        UpdateMyLocationCommand command, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReport,
            ActorRole.Monitor, ActorRole.Provider);
        if (authorized.IsFailure)
            return Result.Failure<DutyLocationStatus>(authorized.Error);
        if (!command.Consent)
            return Result.Failure<DutyLocationStatus>(ApplicationErrors.Validation(
                "Explicit consent from the person is required to share their location."));

        var point = GeoPoint.Create(command.Latitude, command.Longitude);
        if (point.IsFailure)
            return Result.Failure<DutyLocationStatus>(point.Error);

        var actor = await actors.GetByIdAsync(current.ActorId, cancellationToken);
        if (actor is null)
            return Result.Failure<DutyLocationStatus>(ApplicationErrors.NotFound("Actor"));

        var ttl = TimeSpan.FromMinutes(Math.Clamp(command.TtlMinutes, 5, 720));
        var shared = actor.ShareDutyLocation(point.Value, clock.UtcNow, ttl);
        if (shared.IsFailure)
            return Result.Failure<DutyLocationStatus>(shared.Error);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(new DutyLocationStatus(
            true, actor.DutyLocationUpdatedAt, actor.DutyLocationExpiresAt));
    }
}

public sealed class StopSharingLocationHandler(
    IActorRepository actors,
    IUnitOfWork unitOfWork,
    ICurrentActor current)
{
    public async Task<Result<DutyLocationStatus>> HandleAsync(
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReport,
            ActorRole.Monitor, ActorRole.Provider);
        if (authorized.IsFailure)
            return Result.Failure<DutyLocationStatus>(authorized.Error);

        var actor = await actors.GetByIdAsync(current.ActorId, cancellationToken);
        if (actor is null)
            return Result.Failure<DutyLocationStatus>(ApplicationErrors.NotFound("Actor"));

        actor.StopSharingLocation();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(new DutyLocationStatus(false, null, null));
    }
}

public sealed record OnDutyLocation(
    Guid ActorId,
    string DisplayName,
    string? Zone,
    double Latitude,
    double Longitude,
    DateTimeOffset UpdatedAt,
    DateTimeOffset ExpiresAt);

/// <summary>
/// Exact on-duty positions for coordination only: Eleos_Coordinador or
/// Administrator with coordination:manage, unexpired shares only.
/// Volunteers never see each other's exact position.
/// </summary>
public sealed class ListOnDutyLocationsHandler(
    IActorRepository actors,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<IReadOnlyList<OnDutyLocation>>> HandleAsync(
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CoordinationManage,
            ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<IReadOnlyList<OnDutyLocation>>(authorized.Error);

        var now = clock.UtcNow;
        var onDuty = await actors.ListOnDutyAsync(now, cancellationToken);
        IReadOnlyList<OnDutyLocation> items = onDuty
            .Where(a => a.IsOnDutyAt(now))
            .Select(a => new OnDutyLocation(
                a.Id, a.DisplayName, a.Zone,
                a.DutyLatitude!.Value, a.DutyLongitude!.Value,
                a.DutyLocationUpdatedAt!.Value, a.DutyLocationExpiresAt!.Value))
            .ToList();
        return Result.Success(items);
    }
}
