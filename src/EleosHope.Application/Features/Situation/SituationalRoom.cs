using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Aggregates;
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

public sealed record SituationalRoomQuery(SituationScale Scale = SituationScale.Neighborhood);

/// <summary>Count of one labelled kind (urgency, need, resource).</summary>
public sealed record SituationCount(string Kind, int Count);

/// <summary>
/// One geographic bucket of the situational room. Aggregate only:
/// no names, no identities, no exact positions, no case ids.
/// Case-derived numbers are suppressed (null, <see cref="CasesSuppressed"/>)
/// when the bucket holds fewer than
/// <see cref="SituationalRoomAggregator.SuppressionThreshold"/> active
/// cases, so a lone situation in a zone cannot be singled out.
/// Resource and volunteer counts are not suppressed: offers are
/// published to be found, and volunteers are counted, never located.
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

public sealed record SituationalRoomResponse(
    DateTimeOffset GeneratedAt,
    SituationScale Scale,
    IReadOnlyList<SituationZone> Zones);

/// <summary>
/// Pure aggregation behind the situational room (Arlex, 2026-12-20):
/// open in aggregate to raise awareness and call to action, exposing
/// nobody. Inputs are whole aggregates; the output never carries an
/// exact location, a name or an id — that is enforced by the shape
/// of <see cref="SituationZone"/>, not by caller discipline.
/// </summary>
public static class SituationalRoomAggregator
{
    /// <summary>Minimum active cases for case numbers to be shown per zone.</summary>
    public const int SuppressionThreshold = 3;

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

        foreach (var careCase in activeCases.Where(c => c.Status != CaseStatus.Closed))
        {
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
            }
        }

        foreach (var commitment in activeCommitments.Where(c =>
                     c.Status is CommitmentStatus.Proposed or CommitmentStatus.Accepted))
        {
            // On the way = accepted and heading to the case; proposed
            // is still waiting for the provider's yes.
            if (commitment.Status != CommitmentStatus.Accepted)
                continue;
            if (caseZoneById.TryGetValue(commitment.CaseId, out var zone))
                Bucket(zone).CommitmentsOnTheWay++;
        }

        foreach (var volunteer in volunteersOnDuty.Where(a => a.IsOnDutyAt(now)))
            Bucket(ZoneOf(volunteer.Zone)).VolunteersOnDuty++;

        // City scale always shows its single bucket, even when empty,
        // so the public page has a stable shape.
        if (scale == SituationScale.City && zones.Count == 0)
            Bucket(CityZoneName);

        return new SituationalRoomResponse(
            now, scale, zones.Values.Select(b => b.Build(scale)).ToList());
    }

    private sealed class ZoneBuilder(string zone)
    {
        public int ActiveCases;
        public int CommitmentsOnTheWay;
        public int VolunteersOnDuty;
        public Dictionary<string, int> ByUrgency { get; } = [];
        public Dictionary<string, int> Needs { get; } = [];
        public Dictionary<string, int> Resources { get; } = [];

        public SituationZone Build(SituationScale scale)
        {
            // Suppression protects a lone situation in its zone. The
            // city bucket aggregates everything, so it is shown whole:
            // awareness is the point of the room (Arlex, 2026-12-20).
            var suppressed = scale == SituationScale.Neighborhood
                             && ActiveCases is > 0 and < SuppressionThreshold;
            return new SituationZone(
                zone,
                suppressed ? null : ActiveCases,
                suppressed,
                suppressed ? [] : Counts(ByUrgency),
                suppressed ? [] : Counts(Needs),
                Counts(Resources),
                CommitmentsOnTheWay,
                VolunteersOnDuty);
        }

        private static IReadOnlyList<SituationCount> Counts(Dictionary<string, int> counts) =>
            counts.OrderByDescending(kv => kv.Value)
                .Select(kv => new SituationCount(kv.Key, kv.Value))
                .ToList();
    }
}

/// <summary>
/// Situational room for agents: same aggregate the public /sala page
/// shows, behind the situation:read-aggregate scope every volunteer
/// already holds. The public page calls the aggregator directly —
/// the aggregate is designed to be open (awareness + call to action)
/// and carries nothing sensitive by construction.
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
        var authorized = Authorization.Require(current, Scopes.SituationReadAggregate);
        if (authorized.IsFailure)
            return Result.Failure<SituationalRoomResponse>(authorized.Error);
        return Result.Success(await LoadAsync(query.Scale, cancellationToken));
    }

    /// <summary>Shared load for the MCP tool and the public /sala page.</summary>
    public async Task<SituationalRoomResponse> LoadAsync(
        SituationScale scale, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var activeCases = await cases.ListActiveAsync(cancellationToken);
        var allProviders = await providers.ListAsync(cancellationToken);
        var activeCommitments = await commitments.ListActiveAsync(cancellationToken);
        var onDuty = await actors.ListOnDutyAsync(now, cancellationToken);

        var providerActors = await actors.ListByIdsAsync(
            allProviders.Select(p => p.ActorId).Distinct().ToList(), cancellationToken);
        var zoneByActorId = providerActors.ToDictionary(a => a.Id, a => a.Zone);
        var providerZones = allProviders.ToDictionary(
            p => p.Id, p => zoneByActorId.GetValueOrDefault(p.ActorId));

        return SituationalRoomAggregator.Aggregate(
            scale, now, activeCases, allProviders, providerZones,
            activeCommitments, onDuty);
    }
}
