using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Situation;

/// <summary>
/// Geographic scale of the situational room. Only two scales exist
/// today because the only public geography in the model is the
/// textual zone (case public area / actor zone): there is no
/// district catalogue yet, so "distrito" cannot be derived honestly.
/// When a zone→district catalogue lands, add District here.
/// </summary>
public enum SituationScale
{
    /// <summary>One bucket per textual zone (barrio).</summary>
    Neighborhood,
    /// <summary>One bucket for the whole city (Valencia).</summary>
    City
}

/// <summary>
/// Room query; the optional parameters are how the Administrator's
/// agent asks in natural language for specific indicators
/// (scale/zone/period/type). Nulls fall back to the persisted
/// dashboard configuration.
/// </summary>
public sealed record SituationalRoomQuery(
    SituationScale? Scale = null,
    string? Zone = null,
    int? PeriodDays = null,
    string? ResourceType = null,
    string? Urgency = null);

/// <summary>Count of one labelled kind (urgency, need, resource).</summary>
public sealed record SituationCount(string Kind, int Count);

/// <summary>
/// One geographic bucket of the situational room. The room is the
/// Administrator's view of the whole system (Arlex, 2026-12-20), so
/// nothing is suppressed here: the owner sees every zone whole.
/// Zero exposure still holds outside this view — the room is never
/// public and never a volunteer's.
/// </summary>
public sealed record SituationZone(
    string Zone,
    int? ActiveCases,
    bool CasesSuppressed,
    IReadOnlyList<SituationCount> CasesByUrgency,
    IReadOnlyList<SituationCount> Needs,
    IReadOnlyList<SituationCount> ResourcesAvailable,
    int CommitmentsOnTheWay,
    int VolunteersOnDuty);

/// <summary>
/// One map pin of the Administrator's situational room: an incident
/// at its exact position or a located service/resource offer.
/// Administrator-only by construction of the callers (session role
/// on /sala, coordination scope + Administrator role on MCP); exact
/// case positions never leave through any other view.
/// </summary>
public sealed record SituationMapPin(
    string Kind,
    Guid Id,
    double Latitude,
    double Longitude,
    string Zone,
    string? Urgency,
    string? Status,
    IReadOnlyList<SituationCount> Needs,
    string? Resource,
    int? Quantity,
    string? Provider,
    string? Address);

public sealed record SituationalRoomResponse(
    DateTimeOffset GeneratedAt,
    SituationScale Scale,
    IReadOnlyList<SituationZone> Zones,
    IReadOnlyList<SituationMapPin> Pins,
    SituationalDashboard Dashboard);

/// <summary>
/// Pure aggregation behind the situational room. Correction by
/// Arlex, 2026-12-20: the room belongs to the Administrator user —
/// it shows the whole system, every geography where an incident or
/// a service/resource offer was generated, pins included. It is not
/// public and not a volunteer view; callers enforce Administrator
/// before this data is produced for anyone.
/// </summary>
public static class SituationalRoomAggregator
{
    public const string CityZoneName = "Valencia";
    public const string UnknownZoneName = "Sin zona indicada";

    public static SituationalRoomResponse Aggregate(
        SituationScale scale,
        DateTimeOffset now,
        IReadOnlyList<CareCase> activeCases,
        IReadOnlyList<Provider> providers,
        IReadOnlyDictionary<Guid, string?> providerZones,
        IReadOnlyList<Commitment> activeCommitments,
        IReadOnlyList<Actor> volunteersOnDuty)
    {
        string ZoneOf(string? zone) => scale == SituationScale.City
            ? CityZoneName
            : string.IsNullOrWhiteSpace(zone) ? UnknownZoneName : zone.Trim();

        var caseZoneById = activeCases.ToDictionary(
            c => c.Id, c => ZoneOf(c.PublicLocation.Area));

        var zones = new SortedDictionary<string, ZoneBuilder>(StringComparer.OrdinalIgnoreCase);
        ZoneBuilder Bucket(string zone)
        {
            if (!zones.TryGetValue(zone, out var builder))
                zones[zone] = builder = new ZoneBuilder(zone);
            return builder;
        }

        var pins = new List<SituationMapPin>();

        foreach (var careCase in activeCases.Where(c => c.Status != CaseStatus.Closed))
        {
            pins.Add(new SituationMapPin(
                "case", careCase.Id,
                careCase.ExactLocation.Latitude, careCase.ExactLocation.Longitude,
                ZoneOf(careCase.PublicLocation.Area),
                careCase.Urgency.Level.ToString(), careCase.Status.ToString(),
                careCase.RemainingNeeds()
                    .GroupBy(n => n.Type.ToString())
                    .Select(g => new SituationCount(g.Key, g.Sum(n => n.Quantity)))
                    .ToList(),
                null, careCase.PeopleCount, null, null));
            var bucket = Bucket(ZoneOf(careCase.PublicLocation.Area));
            bucket.ActiveCases++;
            bucket.ByUrgency[careCase.Urgency.Level.ToString()] =
                bucket.ByUrgency.GetValueOrDefault(careCase.Urgency.Level.ToString()) + 1;
            foreach (var need in careCase.RemainingNeeds())
                bucket.Needs[need.Type.ToString()] =
                    bucket.Needs.GetValueOrDefault(need.Type.ToString()) + need.Quantity;
        }

        foreach (var provider in providers)
        {
            var zone = ZoneOf(providerZones.GetValueOrDefault(provider.Id));
            foreach (var offer in provider.CapacityOffers.Where(o =>
                         o.ExpiresAt > now && o.Schedule.IsAvailableAt(now)
                         && o.Capacity.Available > 0))
            {
                var bucket = Bucket(zone);
                bucket.Resources[offer.Resource.ToString()] =
                    bucket.Resources.GetValueOrDefault(offer.Resource.ToString())
                    + offer.Capacity.Available;
                // Every offer is located (Arlex, 2026-12-20): pin it
                // at its node's point so the Administrator sees where
                // each service/resource can be disposed of.
                var node = provider.Nodes.FirstOrDefault(n => n.Id == offer.NodeId);
                if (node is not null)
                    pins.Add(new SituationMapPin(
                        "offer", offer.Id,
                        node.Area.Center.Latitude, node.Area.Center.Longitude,
                        zone, null, null, [],
                        offer.Resource.ToString(), offer.Capacity.Available,
                        provider.DisplayName, node.Address));
            }
            foreach (var transport in provider.TransportOffers.Where(
                         t => t.Schedule.IsAvailableAt(now)))
            {
                pins.Add(new SituationMapPin(
                    "offer", transport.Id,
                    transport.Area.Center.Latitude, transport.Area.Center.Longitude,
                    ZoneOf(providerZones.GetValueOrDefault(provider.Id)),
                    null, null, [],
                    "Transport:" + transport.Mode, transport.PassengerCapacity,
                    provider.DisplayName, null));
            }
        }

        foreach (var commitment in activeCommitments.Where(c =>
                     c.Status is CommitmentStatus.Proposed or CommitmentStatus.Accepted
                     or CommitmentStatus.DepartureConfirmed))
        {
            // On the way = accepted and heading to the case; proposed
            // is still waiting for the provider's yes.
            if (commitment.Status is not (CommitmentStatus.Accepted
                    or CommitmentStatus.DepartureConfirmed))
                continue;
            if (caseZoneById.TryGetValue(commitment.CaseId, out var zone))
                Bucket(zone).CommitmentsOnTheWay++;
        }

        foreach (var volunteer in volunteersOnDuty.Where(a => a.IsOnDutyAt(now)))
            Bucket(ZoneOf(volunteer.Zone)).VolunteersOnDuty++;

        // City scale always shows its single bucket, even when empty,
        // so the page has a stable shape.
        if (scale == SituationScale.City && zones.Count == 0)
            Bucket(CityZoneName);

        return new SituationalRoomResponse(
            now, scale, zones.Values.Select(b => b.Build()).ToList(), pins,
            // Aggregator alone has no history inputs; the handler
            // replaces this with the real dashboard.
            SituationalDashboardBuilder.Build(
                SituationalDashboardConfig.Default, now, activeCases.ToList(),
                providers, providerZones, activeCommitments.ToList(),
                volunteersOnDuty));
    }

    private sealed class ZoneBuilder(string zone)
    {
        public int ActiveCases;
        public int CommitmentsOnTheWay;
        public int VolunteersOnDuty;
        public Dictionary<string, int> ByUrgency { get; } = [];
        public Dictionary<string, int> Needs { get; } = [];
        public Dictionary<string, int> Resources { get; } = [];

        public SituationZone Build() =>
            // No suppression: this is the Administrator's whole-system
            // view (Arlex, 2026-12-20). CasesSuppressed stays in the
            // shape, always false, so clients need no migration.
            new(
                zone,
                ActiveCases,
                false,
                Counts(ByUrgency),
                Counts(Needs),
                Counts(Resources),
                CommitmentsOnTheWay,
                VolunteersOnDuty);

        private static IReadOnlyList<SituationCount> Counts(Dictionary<string, int> counts) =>
            counts.OrderByDescending(kv => kv.Value)
                .Select(kv => new SituationCount(kv.Key, kv.Value))
                .ToList();
    }
}

/// <summary>
/// Situational room for agents: Administrator-only (Arlex,
/// 2026-12-20). Requires the coordination:manage scope AND the
/// Administrator role — the owner's key. Eleos_Coordinador is the
/// coordinating software itself, not a user, and volunteers never
/// hold coordination:manage, so no volunteer agent can open the
/// room. The /sala page enforces the same role on the session.
/// </summary>
public sealed class SituationalRoomHandler(
    ICareCaseRepository cases,
    IProviderRepository providers,
    ICommitmentRepository commitments,
    IActorRepository actors,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<SituationalRoomResponse>> HandleAsync(
        SituationalRoomQuery query, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(
            current, Scopes.CoordinationManage, ActorRole.Administrator);
        if (authorized.IsFailure)
            return Result.Failure<SituationalRoomResponse>(authorized.Error);
        return Result.Success(await LoadAsync(query, cancellationToken));
    }

    /// <summary>
    /// Shared load for the MCP tool and the /sala page. Callers must
    /// have enforced Administrator first (HandleAsync does for MCP;
    /// the page checks the session actor's role).
    /// </summary>
    public async Task<SituationalRoomResponse> LoadAsync(
        SituationalRoomQuery query, CancellationToken cancellationToken = default,
        Guid? administratorActorId = null)
    {
        var now = clock.UtcNow;
        // Persisted per-Administrator configuration is the base;
        // explicit query parameters (the agent asking in natural
        // language for specific indicators) override it per request.
        var adminId = administratorActorId ?? current.ActorId;
        var admin = adminId == Guid.Empty
            ? null
            : await actors.GetByIdAsync(adminId, cancellationToken);
        var config = SituationalDashboardConfig
            .FromJson(admin?.SituationalDashboardConfigJson);
        config = (config with
        {
            Scale = query.Scale is { } scale
                ? scale == SituationScale.City ? "ciudad" : "barrio"
                : config.Scale,
            Zone = query.Zone ?? config.Zone,
            PeriodDays = query.PeriodDays ?? config.PeriodDays,
            ResourceType = query.ResourceType ?? config.ResourceType,
            Urgency = query.Urgency ?? config.Urgency
        }).Normalized();

        var allCases = await cases.ListAllAsync(cancellationToken);
        var activeCases = allCases
            .Where(c => c.Status != Domain.Cases.Enums.CaseStatus.Closed).ToList();
        var allProviders = await providers.ListAsync(cancellationToken);
        var allCommitments = await commitments.ListAllAsync(cancellationToken);
        var activeCommitments = allCommitments
            .Where(c => c.Status is Domain.Coordination.Enums.CommitmentStatus.Proposed
                        or Domain.Coordination.Enums.CommitmentStatus.Accepted
                        or Domain.Coordination.Enums.CommitmentStatus.DepartureConfirmed)
            .ToList();
        var onDuty = await actors.ListOnDutyAsync(now, cancellationToken);

        var providerActors = await actors.ListByIdsAsync(
            allProviders.Select(p => p.ActorId).Distinct().ToList(), cancellationToken);
        var zoneByActorId = providerActors.ToDictionary(a => a.Id, a => a.Zone);
        var providerZones = allProviders.ToDictionary(
            p => p.Id, p => zoneByActorId.GetValueOrDefault(p.ActorId));

        var roomScale = config.Scale == "ciudad"
            ? SituationScale.City : SituationScale.Neighborhood;
        var room = SituationalRoomAggregator.Aggregate(
            roomScale, now, activeCases, allProviders, providerZones,
            activeCommitments, onDuty);
        var dashboard = SituationalDashboardBuilder.Build(
            config, now, allCases, allProviders, providerZones,
            allCommitments, onDuty);

        // Zone/type/urgency filters narrow the map and zone cards too.
        var pins = room.Pins.Where(pin =>
            (config.Zone is null || string.Equals(
                pin.Zone, config.Zone, StringComparison.OrdinalIgnoreCase))
            && (config.ResourceType is null || pin.Kind != "offer"
                || string.Equals(pin.Resource, config.ResourceType,
                    StringComparison.OrdinalIgnoreCase))
            && (config.Urgency is null || pin.Kind != "case"
                || string.Equals(pin.Urgency, config.Urgency,
                    StringComparison.OrdinalIgnoreCase))).ToList();
        var zones = config.Zone is null
            ? room.Zones
            : room.Zones.Where(z => string.Equals(
                z.Zone, config.Zone, StringComparison.OrdinalIgnoreCase)).ToList();

        return room with { Pins = pins, Zones = zones, Dashboard = dashboard };
    }

    /// <summary>Page load: configuration comes from the session Administrator.</summary>
    public Task<SituationalRoomResponse> LoadForAdministratorAsync(
        Guid administratorActorId, string? escala,
        CancellationToken cancellationToken = default) =>
        LoadAsync(new SituationalRoomQuery(
            string.Equals(escala, "ciudad", StringComparison.OrdinalIgnoreCase)
                ? SituationScale.City
                : string.Equals(escala, "barrio", StringComparison.OrdinalIgnoreCase)
                    ? SituationScale.Neighborhood
                    : null), cancellationToken, administratorActorId);
}
