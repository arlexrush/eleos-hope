using System.Text.Json;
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
/// Administrator situational dashboard (Arlex, 2026-12-20): fully
/// configurable, generated through natural language — the
/// Administrator tells their agent what to see, the agent applies it
/// with the administration MCP tools (situational_room with
/// scale/zone/period/type parameters, configure_situational_dashboard
/// for cards/order/filters), the configuration persists per
/// Administrator and /sala renders it, refreshing live indicators
/// periodically. Administrative report always visible on /sala.
///
/// Only metrics the real data sustains: cases carry ReportedAt and
/// Status, commitments carry Status/ReservedQuantity/offer — there
/// is no accepted-at or closed-at timestamp in the model, so
/// response/resolution times are reported as unavailable, never
/// invented. Commitment mobilisation cannot be period-filtered for
/// the same reason; history periods filter by case ReportedAt.
/// </summary>
public sealed record SituationalDashboardConfig(
    IReadOnlyList<string> Cards,
    string Scale,
    string? Zone,
    int PeriodDays,
    string? ResourceType,
    string? Urgency)
{
    public static readonly string[] KnownCards =
        ["map", "live", "history", "mobilization", "impact", "zones"];

    public static SituationalDashboardConfig Default { get; } =
        new(KnownCards, "barrio", null, 30, null, null);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static SituationalDashboardConfig FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Default;
        try
        {
            var parsed = JsonSerializer.Deserialize<SituationalDashboardConfig>(json, JsonOptions);
            return parsed is null ? Default : parsed.Normalized();
        }
        catch (JsonException)
        {
            return Default;
        }
    }

    /// <summary>Keeps only known cards (order preserved), sane filters.</summary>
    public SituationalDashboardConfig Normalized()
    {
        var cards = Cards
            .Select(c => c.Trim().ToLowerInvariant())
            .Where(KnownCards.Contains)
            .Distinct()
            .ToList();
        return this with
        {
            Cards = cards.Count > 0 ? cards : KnownCards,
            Scale = Scale.Equals("ciudad", StringComparison.OrdinalIgnoreCase)
                    || Scale.Equals("city", StringComparison.OrdinalIgnoreCase)
                ? "ciudad" : "barrio",
            Zone = string.IsNullOrWhiteSpace(Zone) ? null : Zone.Trim(),
            PeriodDays = Math.Clamp(PeriodDays, 1, 365),
            ResourceType = string.IsNullOrWhiteSpace(ResourceType) ? null : ResourceType.Trim(),
            Urgency = string.IsNullOrWhiteSpace(Urgency) ? null : Urgency.Trim()
        };
    }
}

public sealed record DashboardLive(
    int ActiveCases,
    IReadOnlyList<SituationCount> CasesByUrgency,
    IReadOnlyList<SituationCount> PendingNeeds,
    IReadOnlyList<SituationCount> ResourcesAvailable,
    int CommitmentsOnTheWay,
    int VolunteersOnDuty);

public sealed record DashboardHistoryBucket(string Period, int Reported, int Closed);

public sealed record DashboardHistory(
    int PeriodDays,
    int ReportedInPeriod,
    int ClosedInPeriod,
    int ClosedTotal,
    IReadOnlyList<DashboardHistoryBucket> Buckets,
    string ResponseTimesNote);

public sealed record DashboardMobilization(
    IReadOnlyList<SituationCount> CommitmentsByStatus,
    int AcceptedOrCompleted,
    int Completed,
    double? AcceptanceRate,
    IReadOnlyList<SituationCount> ResourcesMobilizedByType,
    IReadOnlyList<SituationCount> ResourcesMobilizedByZone);

public sealed record DashboardZoneImpact(
    string Zone,
    int CasesTotal,
    int CasesActive,
    int CasesClosed,
    double? ResolvedShare,
    int CommitmentsAcceptedOrCompleted,
    int ResourcesMobilized,
    int ResourcesAvailable,
    int VolunteersOnDuty);

public sealed record SituationalDashboard(
    SituationalDashboardConfig Config,
    DashboardLive Live,
    DashboardHistory History,
    DashboardMobilization Mobilization,
    IReadOnlyList<DashboardZoneImpact> ImpactByZone);

public static class SituationalDashboardBuilder
{
    public static SituationalDashboard Build(
        SituationalDashboardConfig config,
        DateTimeOffset now,
        IReadOnlyList<CareCase> allCases,
        IReadOnlyList<Provider> providers,
        IReadOnlyDictionary<Guid, string?> providerZones,
        IReadOnlyList<Commitment> allCommitments,
        IReadOnlyList<Actor> volunteersOnDuty)
    {
        bool ZoneMatches(string? zone) => config.Zone is null
            || string.Equals(zone?.Trim(), config.Zone, StringComparison.OrdinalIgnoreCase);
        bool ResourceMatches(string resource) => config.ResourceType is null
            || string.Equals(resource, config.ResourceType, StringComparison.OrdinalIgnoreCase);

        var cases = allCases.Where(c => ZoneMatches(c.PublicLocation.Area)).ToList();
        var active = cases.Where(c => c.Status != CaseStatus.Closed).ToList();
        var caseZone = allCases.ToDictionary(c => c.Id, c => c.PublicLocation.Area);
        var offerResource = providers
            .SelectMany(p => p.CapacityOffers.Select(o => (o.Id, Resource: o.Resource.ToString())))
            .ToDictionary(x => x.Id, x => x.Resource);

        var live = new DashboardLive(
            active.Count,
            Counts(active.GroupBy(c => c.Urgency.Level.ToString())
                .Select(g => (g.Key, g.Count()))),
            Counts(active.SelectMany(c => c.RemainingNeeds())
                .GroupBy(n => n.Type.ToString())
                .Select(g => (g.Key, g.Sum(n => n.Quantity)))),
            Counts(providers
                .Where(p => ZoneMatches(providerZones.GetValueOrDefault(p.Id)))
                .SelectMany(p => p.CapacityOffers)
                .Where(o => o.ExpiresAt > now && o.Schedule.IsAvailableAt(now)
                            && o.Capacity.Available > 0
                            && ResourceMatches(o.Resource.ToString()))
                .GroupBy(o => o.Resource.ToString())
                .Select(g => (g.Key, g.Sum(o => o.Capacity.Available)))),
            allCommitments.Count(c => c.Status == CommitmentStatus.Accepted
                && caseZone.TryGetValue(c.CaseId, out var z) && ZoneMatches(z)),
            volunteersOnDuty.Count(a => a.IsOnDutyAt(now) && ZoneMatches(a.Zone)));

        var since = now.AddDays(-config.PeriodDays);
        var inPeriod = cases.Where(c => c.ReportedAt >= since).ToList();
        var buckets = Enumerable.Range(0, config.PeriodDays)
            .Select(offset => since.Date.AddDays(offset))
            .Select(day => new DashboardHistoryBucket(
                day.ToString("yyyy-MM-dd"),
                inPeriod.Count(c => c.ReportedAt.Date == day),
                inPeriod.Count(c => c.ReportedAt.Date == day && c.Status == CaseStatus.Closed)))
            .Where(b => b.Reported > 0 || config.PeriodDays <= 31)
            .ToList();
        var history = new DashboardHistory(
            config.PeriodDays,
            inPeriod.Count,
            inPeriod.Count(c => c.Status == CaseStatus.Closed),
            cases.Count(c => c.Status == CaseStatus.Closed),
            buckets,
            "Tiempos de respuesta/resolución: no disponibles — el modelo " +
            "no guarda cuándo se aceptó un compromiso ni cuándo se cerró " +
            "un caso; no se inventan.");

        var mobilized = allCommitments
            .Where(c => c.Status is CommitmentStatus.Accepted or CommitmentStatus.Completed)
            .Where(c => caseZone.TryGetValue(c.CaseId, out var z) && ZoneMatches(z))
            .ToList();
        var decided = allCommitments.Count(c => c.Status is CommitmentStatus.Accepted
            or CommitmentStatus.Completed or CommitmentStatus.Declined
            or CommitmentStatus.Expired);
        var mobilization = new DashboardMobilization(
            Counts(allCommitments.GroupBy(c => c.Status.ToString())
                .Select(g => (g.Key, g.Count()))),
            mobilized.Count,
            mobilized.Count(c => c.Status == CommitmentStatus.Completed),
            decided == 0 ? null : (double)mobilized.Count / decided,
            Counts(mobilized
                .GroupBy(c => offerResource.GetValueOrDefault(c.OfferId, "Transport"))
                .Where(g => ResourceMatches(g.Key))
                .Select(g => (g.Key, g.Sum(c => c.ReservedQuantity)))),
            Counts(mobilized
                .GroupBy(c => caseZone.GetValueOrDefault(c.CaseId, SituationalRoomAggregator.UnknownZoneName))
                .Select(g => (g.Key, g.Sum(c => c.ReservedQuantity)))));

        var impact = cases
            .GroupBy(c => c.PublicLocation.Area)
            .Select(g =>
            {
                var zoneMobilized = mobilized
                    .Where(c => caseZone.GetValueOrDefault(c.CaseId) == g.Key).ToList();
                var closed = g.Count(c => c.Status == CaseStatus.Closed);
                return new DashboardZoneImpact(
                    g.Key,
                    g.Count(),
                    g.Count(c => c.Status != CaseStatus.Closed),
                    closed,
                    g.Count() == 0 ? null : (double)closed / g.Count(),
                    zoneMobilized.Count,
                    zoneMobilized.Sum(c => c.ReservedQuantity),
                    providers
                        .Where(p => string.Equals(
                            providerZones.GetValueOrDefault(p.Id)?.Trim(), g.Key,
                            StringComparison.OrdinalIgnoreCase))
                        .SelectMany(p => p.CapacityOffers)
                        .Where(o => o.ExpiresAt > now && o.Schedule.IsAvailableAt(now))
                        .Sum(o => o.Capacity.Available),
                    volunteersOnDuty.Count(a => a.IsOnDutyAt(now)
                        && string.Equals(a.Zone?.Trim(), g.Key,
                            StringComparison.OrdinalIgnoreCase)));
            })
            .OrderByDescending(z => z.CasesTotal)
            .ToList();

        return new SituationalDashboard(config, live, history, mobilization, impact);
    }

    private static IReadOnlyList<SituationCount> Counts(
        IEnumerable<(string Kind, int Count)> counts) =>
        counts.OrderByDescending(c => c.Count)
            .Select(c => new SituationCount(c.Kind, c.Count))
            .ToList();
}

/// <summary>
/// Reads/writes the Administrator's persisted dashboard configuration.
/// Same gate as the room: coordination:manage + Administrator role.
/// </summary>
public sealed class SituationalDashboardConfigHandler(
    IActorRepository actors,
    IUnitOfWork unitOfWork,
    ICurrentActor current)
{
    public async Task<Result<SituationalDashboardConfig>> GetAsync(
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorize();
        if (authorized.IsFailure)
            return Result.Failure<SituationalDashboardConfig>(authorized.Error);
        var actor = await actors.GetByIdAsync(current.ActorId, cancellationToken);
        return Result.Success(
            SituationalDashboardConfig.FromJson(actor?.SituationalDashboardConfigJson));
    }

    public async Task<Result<SituationalDashboardConfig>> ConfigureAsync(
        SituationalDashboardConfig config, CancellationToken cancellationToken = default)
    {
        var authorized = Authorize();
        if (authorized.IsFailure)
            return Result.Failure<SituationalDashboardConfig>(authorized.Error);
        var actor = await actors.GetByIdAsync(current.ActorId, cancellationToken);
        if (actor is null)
            return Result.Failure<SituationalDashboardConfig>(
                ApplicationErrors.NotFound("Actor"));
        var normalized = config.Normalized();
        var set = actor.SetSituationalDashboardConfig(normalized.ToJson());
        if (set.IsFailure)
            return Result.Failure<SituationalDashboardConfig>(set.Error);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(normalized);
    }

    private Result Authorize() => Authorization.Require(
        current, Scopes.CoordinationManage, ActorRole.Administrator);
}
