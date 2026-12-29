using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Features.Cases;

public sealed record TrackCaseResourcesQuery(Guid CaseId);

/// <summary>Where the tracked position came from.</summary>
public enum TrackedPositionSource
{
    /// <summary>Provider's consented, unexpired on-duty position (live).</summary>
    Live,
    /// <summary>Located node of the committed offer (static origin).</summary>
    Node,
    /// <summary>No usable position: distance and ETA are unknown, never invented.</summary>
    Unknown
}

/// <summary>
/// One committed resource on its way to the case. Latitude/Longitude are
/// the provider's exact position and are only present while the
/// commitment is active (Proposed/Accepted) — see the privacy exception
/// on <see cref="TrackCaseResourcesHandler"/>. DistanceKm/EtaMinutes are
/// estimates (haversine over an assumed urban speed), null when the
/// position is unknown.
/// </summary>
public sealed record TrackedResource(
    Guid CommitmentId,
    ResourceType? Resource,
    int ReservedQuantity,
    Guid ProviderId,
    string? ProviderName,
    CommitmentStatus Status,
    TrackedPositionSource PositionSource,
    double? Latitude,
    double? Longitude,
    DateTimeOffset? PositionUpdatedAt,
    double? DistanceKm,
    int? EtaMinutes,
    TransportMode? TransportMode,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? DepartureConfirmedAt = null,
    DateTimeOffset? ArrivalConfirmedAt = null);

public sealed record TrackCaseResourcesResponse(
    Guid CaseId,
    string PublicArea,
    DateTimeOffset TrackedAt,
    IReadOnlyList<TrackedResource> Resources);

/// <summary>
/// Route tracking for the monitor at the scene (Arlex, 2026-12-20):
/// for each proposed/accepted commitment of their case, where the
/// resource is coming from, how far it is and its estimated arrival.
///
/// Privacy exception, deliberate and narrow: a provider's exact on-duty
/// position is normally readable only by Eleos_Coordinador. While a
/// commitment to this case is active, the monitor who reported the case
/// (the person waiting at the scene) and Eleos_Coordinador may also see
/// that provider's exact position, because the provider consented to
/// share it on duty precisely so the help can be coordinated to the
/// scene. Nobody else: another monitor gets Forbidden, closed
/// commitments are not tracked, and an expired/withdrawn share falls
/// back to the offer's located node or to unknown — never invented.
/// </summary>
public sealed class TrackCaseResourcesHandler(
    ICareCaseRepository cases,
    ICommitmentRepository commitments,
    IProviderRepository providers,
    IActorRepository actors,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<TrackCaseResourcesResponse>> HandleAsync(
        TrackCaseResourcesQuery query, CancellationToken cancellationToken = default)
    {
        // Same gate as get_case_status: own cases or coordination.
        var authorized = current.HasScope(Scopes.CoordinationManage)
            ? Authorization.Require(current, Scopes.CoordinationManage)
            : Authorization.Require(current, Scopes.CasesReadOwn);
        if (authorized.IsFailure)
            return Result.Failure<TrackCaseResourcesResponse>(authorized.Error);

        var careCase = await cases.GetByIdAsync(query.CaseId, cancellationToken);
        if (careCase is null)
            return Result.Failure<TrackCaseResourcesResponse>(ApplicationErrors.NotFound("Case"));
        if (careCase.ReportedByActorId != current.ActorId
            && !Authorization.IsEleosCoordinadorOrAdmin(current))
            return Result.Failure<TrackCaseResourcesResponse>(
                ApplicationErrors.Forbidden(
                    "Only the reporting monitor or Eleos_Coordinador can track this case's resources."));

        var now = clock.UtcNow;
        var tracked = new List<TrackedResource>();
        foreach (var commitment in await commitments.ListByCaseIdAsync(query.CaseId, cancellationToken))
        {
            // Only active commitments are tracked; declined/expired/
            // completed ones expose no position at all.
            if (commitment.Status is not (CommitmentStatus.Proposed or CommitmentStatus.Accepted
                    or CommitmentStatus.DepartureConfirmed))
                continue;

            var provider = await providers.GetByIdAsync(commitment.ProviderId, cancellationToken);
            var offer = provider?.CapacityOffers.FirstOrDefault(o => o.Id == commitment.OfferId);

            // 1) Live: provider actor's consented, unexpired on-duty share.
            GeoPoint? point = null;
            var source = TrackedPositionSource.Unknown;
            DateTimeOffset? updatedAt = null;
            if (provider is not null)
            {
                var providerActor = await actors.GetByIdAsync(provider.ActorId, cancellationToken);
                if (providerActor is not null && providerActor.IsOnDutyAt(now))
                {
                    point = GeoPoint.Create(
                        providerActor.DutyLatitude!.Value,
                        providerActor.DutyLongitude!.Value).Value;
                    source = TrackedPositionSource.Live;
                    updatedAt = providerActor.DutyLocationUpdatedAt;
                }
            }

            // 2) Fallback: the located node of the committed offer.
            if (point is null && provider is not null && offer?.NodeId is { } nodeId)
            {
                var node = provider.Nodes.FirstOrDefault(n => n.Id == nodeId);
                if (node is not null)
                {
                    point = node.Area.Center;
                    source = TrackedPositionSource.Node;
                }
            }

            // Transport mode only when it is unambiguous: the committed
            // resource is transport and the provider has exactly one
            // transport offer. Otherwise the prudent urban default.
            TransportMode? mode = offer?.Resource == ResourceType.Transport
                && provider!.TransportOffers.Count == 1
                    ? provider.TransportOffers.Single().Mode
                    : null;

            double? distanceKm = null;
            int? etaMinutes = null;
            if (point is not null)
            {
                var route = RouteEta.Between(point, careCase.ExactLocation, mode);
                distanceKm = Math.Round(route.DistanceKm, 2);
                etaMinutes = route.EtaMinutes;
            }

            tracked.Add(new TrackedResource(
                commitment.Id,
                offer?.Resource,
                commitment.ReservedQuantity,
                commitment.ProviderId,
                provider?.DisplayName,
                commitment.Status,
                source,
                point?.Latitude,
                point?.Longitude,
                updatedAt,
                distanceKm,
                etaMinutes,
                mode,
                commitment.ExpiresAt,
                commitment.DepartureConfirmedAt,
                commitment.ArrivalConfirmedAt));
        }

        // Nearest first, unknown last; accepted before proposed on ties.
        var ordered = tracked
            .OrderBy(t => t.DistanceKm ?? double.MaxValue)
            .ThenBy(t => t.Status)
            .ToList();
        return Result.Success(new TrackCaseResourcesResponse(
            careCase.Id, careCase.PublicLocation.Area, now, ordered));
    }
}
