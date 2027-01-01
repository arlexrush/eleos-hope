using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.Ontology;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Cases;

public sealed record ListMyIncidentsQuery;

/// <summary>One resource/commitment inside a console incident card.</summary>
public sealed record ConsoleResourceState(
    Guid CommitmentId,
    CommitmentStatus Status,
    string HumanState,
    int ReservedQuantity,
    string? ProviderName,
    DateTimeOffset? DepartureConfirmedAt,
    DateTimeOffset? ArrivalConfirmedAt,
    /// <summary>True when this person is the one who must confirm next
    /// (provider: departure; reporting monitor: arrival).</summary>
    bool AwaitingMyConfirmation,
    // App-minimal console (Arlex, 2026-12-31): both sides must know
    // what resource is travelling. Resource travels from proposal on;
    // the origin name/address/point only after acceptance, together
    // with the incident DeliveryPoint (destination), so the console
    // can show addresses and draw origin -> destination once the
    // departure is confirmed. Before acceptance all origin fields
    // are null: a proposal still reveals only the public area.
    ResourceType? Resource = null,
    string? OriginName = null,
    string? OriginAddress = null,
    double? OriginLatitude = null,
    double? OriginLongitude = null,
    // Eleos-served console (2026-12-31): the page must know which
    // proposals are this person's to accept/decline (never another
    // provider's on their own case) and when a proposal expires.
    bool IsMine = false,
    DateTimeOffset? ExpiresAt = null,
    // Vehicle declared on acceptance (2026-12-31): the map draws
    // the orientative route by vehicle; null until accepted or
    // when the provider accepted without declaring one.
    TransportMode? Vehicle = null);

/// <summary>
/// One incident card for the console. Section is "activa" while help
/// is still being arranged/travelling, or "por_confirmar" when every
/// resource already arrived and the card only remains visible until
/// one day after the last arrival (Arlex, 2026-12-29).
/// </summary>
public sealed record ConsoleIncident(
    Guid CaseId,
    string PublicArea,
    CaseStatus CaseStatus,
    string Section,
    string MyRole,
    DateTimeOffset ReportedAt,
    DateTimeOffset? VisibleUntil,
    IReadOnlyList<ConsoleResourceState> Resources,
    // Exact meeting point, only for the reporting monitor and for a
    // provider whose commitment was accepted (2026-12-31); a merely
    // proposed provider sees the public area alone.
    DeliveryPoint? DeliveryPoint = null,
    // Ontology classification (Slice 1, 2026-12-31): the console
    // shows layer and event type with server labels, never invented.
    IncidentLayer Layer = IncidentLayer.Individual,
    IncidentEventType EventType = IncidentEventType.FoodWater,
    string LayerLabel = "Individuo",
    string EventTypeLabel = "Comida / agua",
    string Language = "es",
    // Captured variables with server labels (Slice 2): only for the
    // reporting monitor and a provider who accepted, like the exact
    // meeting point. A merely proposed provider sees type and layer
    // alone; variable values never travel on a proposal.
    IReadOnlyList<IncidentVariableView>? Variables = null);

public sealed record ListMyIncidentsResponse(
    DateTimeOffset ListedAt,
    IReadOnlyList<ConsoleIncident> Active,
    IReadOnlyList<ConsoleIncident> AwaitingConfirmation);

/// <summary>
/// Console incident lifecycle (Arlex, 2026-12-29): only active
/// incidents and incidents awaiting resource confirmation are shown.
/// A card stays visible while any resource is proposed, accepted or
/// travelling (departure confirmed), and for one day after the last
/// resource's arrival; after that it leaves the console. Closed cases
/// and other people's incidents never appear. The person sees the
/// incidents they reported and the ones where they provide a resource.
/// </summary>
public sealed class ListMyIncidentsHandler(
    ICareCaseRepository cases,
    ICommitmentRepository commitments,
    IProviderRepository providers,
    IClock clock,
    ICurrentActor current)
{
    /// <summary>How long an arrived incident remains on the console.</summary>
    public static readonly TimeSpan VisibleAfterArrival = TimeSpan.FromDays(1);

    public async Task<Result<ListMyIncidentsResponse>> HandleAsync(
        ListMyIncidentsQuery query, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReadOwn,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<ListMyIncidentsResponse>(authorized.Error);

        var now = clock.UtcNow;
        var allProviders = await providers.ListAsync(cancellationToken);
        var providerById = allProviders.ToDictionary(p => p.Id);
        var myProviderIds = allProviders
            .Where(p => p.ActorId == current.ActorId).Select(p => p.Id).ToHashSet();
        var allCommitments = await commitments.ListAllAsync(cancellationToken);
        var commitmentsByCase = allCommitments
            .GroupBy(c => c.CaseId).ToDictionary(g => g.Key, g => g.ToList());

        var active = new List<ConsoleIncident>();
        var awaiting = new List<ConsoleIncident>();
        foreach (var careCase in await cases.ListAllAsync(cancellationToken))
        {
            if (careCase.Status == CaseStatus.Closed)
                continue;
            var mine = commitmentsByCase.GetValueOrDefault(careCase.Id) ?? [];
            var iReported = careCase.ReportedByActorId == current.ActorId;
            var iProvide = mine.Any(c => myProviderIds.Contains(c.ProviderId));
            if (!iReported && !iProvide)
                continue;

            var relevant = mine.Where(c => c.Status is not (
                CommitmentStatus.Declined or CommitmentStatus.Expired)).ToList();
            var travelling = relevant.Any(c => c.IsActive);
            var lastArrival = relevant
                .Where(c => c.ArrivalConfirmedAt is not null)
                .Select(c => c.ArrivalConfirmedAt!.Value)
                .DefaultIfEmpty()
                .Max();
            var hasArrival = relevant.Any(c => c.ArrivalConfirmedAt is not null);
            var visibleUntil = hasArrival ? lastArrival + VisibleAfterArrival : (DateTimeOffset?)null;

            // Lifecycle: visible while active/travelling, then one day
            // after the last arrival; afterwards it leaves the console.
            if (!travelling && hasArrival && now > visibleUntil)
                continue;
            if (!travelling && !hasArrival && relevant.Count > 0)
                continue;

            var resources = relevant.Select(c =>
            {
                var provider = providerById.GetValueOrDefault(c.ProviderId);
                var offer = provider?.CapacityOffers
                    .FirstOrDefault(o => o.Id == c.OfferId);
                // Origin details only once the commitment covers the
                // need (accepted and beyond); never on a proposal.
                var node = c.IsCovering && offer?.NodeId is { } nodeId
                    ? provider?.Nodes.FirstOrDefault(n => n.Id == nodeId)
                    : null;
                return new ConsoleResourceState(
                    c.Id, c.Status, HumanState(c.Status), c.ReservedQuantity,
                    provider?.DisplayName,
                    c.DepartureConfirmedAt, c.ArrivalConfirmedAt,
                    AwaitingMyConfirmation:
                        (myProviderIds.Contains(c.ProviderId)
                            && c.Status == CommitmentStatus.Accepted)
                        || (iReported && c.Status is CommitmentStatus.Accepted
                            or CommitmentStatus.DepartureConfirmed),
                    Resource: offer?.Resource,
                    OriginName: node?.Name,
                    // Precise pickup declared on acceptance wins over
                    // the offer node; both only once covering.
                    OriginAddress: c.IsCovering
                        ? c.PickupAddress ?? node?.Address : null,
                    OriginLatitude: c.IsCovering
                        ? c.PickupLatitude ?? node?.Area.Center.Latitude : null,
                    OriginLongitude: c.IsCovering
                        ? c.PickupLongitude ?? node?.Area.Center.Longitude : null,
                    IsMine: myProviderIds.Contains(c.ProviderId),
                    ExpiresAt: c.Status == CommitmentStatus.Proposed
                        ? c.ExpiresAt : null,
                    Vehicle: c.IsCovering ? c.Vehicle : null);
            }).ToList();

            // Differentiated sections: "por_confirmar" groups every
            // card where a resource awaits a departure/arrival
            // confirmation (mine or the other side's) or already
            // arrived within its extra visible day.
            var section = resources.Any(r => r.Status is CommitmentStatus.Accepted
                    or CommitmentStatus.DepartureConfirmed or CommitmentStatus.ArrivalConfirmed)
                ? "por_confirmar" : "activa";
            var iAccepted = mine.Any(c => myProviderIds.Contains(c.ProviderId)
                && c.IsCovering);
            var incident = new ConsoleIncident(
                careCase.Id, careCase.PublicLocation.Area, careCase.Status,
                section, iReported && iProvide ? "monitor_y_proveedor"
                    : iReported ? "monitor" : "proveedor",
                careCase.ReportedAt, travelling ? null : visibleUntil, resources,
                iReported || iAccepted ? DeliveryPoint.For(careCase) : null,
                careCase.Layer, careCase.EventType,
                IncidentCatalog.LayerLabel(careCase.Layer),
                IncidentCatalog.Of(careCase.EventType).Label,
                careCase.Language,
                iReported || iAccepted
                    ? careCase.Variables
                        .Select(v => IncidentVariableDisplay.Of(
                            v, IncidentCatalog.Of(careCase.EventType)))
                        .ToList()
                    : null);
            (section == "activa" ? active : awaiting).Add(incident);
        }

        return Result.Success(new ListMyIncidentsResponse(
            now,
            active.OrderByDescending(i => i.ReportedAt).ToList(),
            awaiting.OrderByDescending(i => i.ReportedAt).ToList()));
    }

    internal static string HumanState(CommitmentStatus status) => status switch
    {
        CommitmentStatus.Proposed => "propuesto",
        CommitmentStatus.Accepted => "aceptado",
        CommitmentStatus.DepartureConfirmed => "salida_confirmada",
        CommitmentStatus.ArrivalConfirmed => "llegada_confirmada",
        CommitmentStatus.Declined => "rechazado",
        CommitmentStatus.Expired => "expirado",
        CommitmentStatus.Completed => "completado",
        _ => status.ToString()
    };
}
