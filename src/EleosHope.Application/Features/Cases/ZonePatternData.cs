using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Cases;

/// <summary>
/// Aggregated zone data for pattern detection (Arlex,
/// 2027-01-02, spec v4.12), second anti-fraud step after the
/// daily limits: the agent may look at previous reports in the
/// same zone ONLY in aggregate — counts by resource type,
/// quantities, repetitions per period — never people, never
/// the exact point, never names, never case ids or notes.
///
/// Privacy guards, by construction:
/// - a minimum number of reports (<see cref="MinimumReports"/>)
///   must stand in the zone and period before any figure is
///   shown; below it the answer is "insufficient data" with
///   no counts at all, so a small zone cannot betray a home;
/// - when the neighbourhood area alone is below the minimum
///   and the agent names the locality, the aggregate widens
///   to the locality and says so (<c>ZoneLevel</c>);
/// - the only person-shaped figure is the caller's own report
///   count in the zone, which is their own data.
///
/// An anti-pattern only justifies asking the monitor in
/// dialogue; it never denies today's help and never sanctions
/// anyone. The dialogue is recorded with
/// <see cref="RecordPatternDialogueHandler"/>; human review
/// happens only when the pattern persists after it.
/// </summary>
public sealed record ZonePatternDataQuery(
    string PublicArea,
    int PeriodDays = 30,
    string? TerritoryLocality = null);

public sealed record ZoneNeedAggregate(
    string NeedType,
    int ReportCount,
    int TotalQuantity,
    double AverageQuantityPerReport,
    double ShareOfReportsPercent);

public sealed record ZonePeriodBucket(
    string Label,
    int ReportCount);

public sealed record ZonePatternDataResponse(
    string PublicArea,
    string ZoneLevel,
    int PeriodDays,
    bool InsufficientData,
    string Message,
    int? TotalReports,
    int? DistinctMonitors,
    int? DistinctDaysWithReports,
    int? OwnReportsInZone,
    double? AveragePeoplePerReport,
    IReadOnlyList<ZonePeriodBucket> Periods,
    IReadOnlyList<ZoneNeedAggregate> Needs,
    IReadOnlyDictionary<string, int> EventTypes,
    string Guidance);

public sealed class GetZonePatternDataHandler(
    ICareCaseRepository cases,
    IClock clock,
    ICurrentActor current)
{
    /// <summary>Minimum reports in zone and period before any
    /// aggregate figure is shown (k-anonymity floor).</summary>
    public const int MinimumReports = 5;

    private const string GuidanceText =
        "Usa este agregado solo para notar patrones o "
        + "antipatrones (repeticiones, cantidades que se salen "
        + "de lo habitual en la zona). Un antipatrón solo "
        + "justifica preguntar al monitor en diálogo, sin "
        + "sonar a interrogatorio: la ayuda de hoy nunca se "
        + "retiene ni se niega por un patrón. Si el monitor "
        + "lo explica, regístralo y sigue; solo si el patrón "
        + "persiste tras el diálogo pasa a revisión humana.";

    public async Task<Result<ZonePatternDataResponse>> HandleAsync(
        ZonePatternDataQuery query, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current,
            Scopes.SituationReadAggregate,
            ActorRole.Monitor, ActorRole.Provider,
            ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<ZonePatternDataResponse>(authorized.Error);

        var area = query.PublicArea?.Trim();
        if (string.IsNullOrWhiteSpace(area))
            return Result.Failure<ZonePatternDataResponse>(
                ApplicationErrors.Validation(
                    "Public area is required (neighbourhood level)."));

        var periodDays = Math.Clamp(query.PeriodDays, 7, 90);
        var since = clock.UtcNow.AddDays(-periodDays);
        var all = await cases.ListAllAsync(cancellationToken);

        bool InPeriod(CareCase c) => c.ReportedAt >= since;
        var zone = all
            .Where(c => InPeriod(c) && string.Equals(
                c.PublicLocation.Area, area,
                StringComparison.OrdinalIgnoreCase))
            .ToList();
        var zoneLevel = "area";

        // Widen before suppressing: a neighbourhood below the
        // minimum aggregates at locality level when the agent
        // names it, and the answer says which zone it used.
        var locality = query.TerritoryLocality?.Trim();
        if (zone.Count < MinimumReports
            && !string.IsNullOrWhiteSpace(locality))
        {
            var widened = all
                .Where(c => InPeriod(c) && string.Equals(
                    c.Territory.Locality, locality,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (widened.Count > zone.Count)
            {
                zone = widened;
                zoneLevel = "locality";
            }
        }

        if (zone.Count < MinimumReports)
            return Result.Success(new ZonePatternDataResponse(
                area, zoneLevel, periodDays,
                InsufficientData: true,
                Message: "Datos insuficientes en esta zona y "
                    + "periodo para mostrar un agregado sin "
                    + "riesgo de señalar un hogar; no se muestra "
                    + "ninguna cifra. Sigue con el reporte "
                    + "normal: la falta de agregado nunca frena "
                    + "la ayuda.",
                TotalReports: null,
                DistinctMonitors: null,
                DistinctDaysWithReports: null,
                OwnReportsInZone: null,
                AveragePeoplePerReport: null,
                Periods: [],
                Needs: [],
                EventTypes: new Dictionary<string, int>(),
                Guidance: GuidanceText));

        var now = clock.UtcNow;
        // The newest bucket has no upper bound: a report made
        // right now belongs to it, so the buckets partition
        // the total instead of dropping today's report.
        ZonePeriodBucket Bucket(string label, double fromDaysAgo, double toDaysAgo) =>
            new(label, zone.Count(c =>
                c.ReportedAt >= now.AddDays(-fromDaysAgo)
                && (toDaysAgo == 0
                    || c.ReportedAt < now.AddDays(-toDaysAgo))));
        var periods = new List<ZonePeriodBucket>
        {
            Bucket("last7Days", 7, 0),
        };
        if (periodDays > 7)
            periods.Add(Bucket("days8To30", Math.Min(periodDays, 30), 7));
        if (periodDays > 30)
            periods.Add(Bucket("days31To90", periodDays, 30));

        var needs = zone
            .SelectMany(c => c.Needs.Select(n => (Case: c, Need: n)))
            .GroupBy(x => x.Need.Type)
            .Select(g => new ZoneNeedAggregate(
                g.Key.ToString(),
                g.Select(x => x.Case.Id).Distinct().Count(),
                g.Sum(x => x.Need.Quantity),
                Math.Round(g.Average(x => (double)x.Need.Quantity), 1),
                Math.Round(
                    100.0 * g.Select(x => x.Case.Id).Distinct().Count()
                        / zone.Count, 1)))
            .OrderByDescending(n => n.ReportCount)
            .ThenBy(n => n.NeedType)
            .ToList();

        var eventTypes = zone
            .GroupBy(c => c.EventType.ToString())
            .ToDictionary(g => g.Key, g => g.Count());

        return Result.Success(new ZonePatternDataResponse(
            area, zoneLevel, periodDays,
            InsufficientData: false,
            Message: zoneLevel == "locality"
                ? "Agregado de la localidad completa: la zona "
                    + "pedida no alcanzaba el mínimo de reportes "
                    + "para mostrar cifras sin señalar un hogar."
                : "Agregado de la zona pedida.",
            TotalReports: zone.Count,
            DistinctMonitors: zone
                .Select(c => c.ReportedByActorId).Distinct().Count(),
            DistinctDaysWithReports: zone
                .Select(c => c.ReportedAt.UtcDateTime.Date)
                .Distinct().Count(),
            OwnReportsInZone: zone.Count(
                c => c.ReportedByActorId == current.ActorId),
            AveragePeoplePerReport: Math.Round(
                zone.Average(c => (double)c.PeopleCount), 1),
            Periods: periods,
            Needs: needs,
            EventTypes: eventTypes,
            Guidance: GuidanceText));
    }
}

/// <summary>
/// Records the pattern-validation dialogue (Arlex, 2027-01-02,
/// spec v4.12): what the agent noticed, what it asked its
/// monitor and what the monitor answered. Explained closes
/// with no consequence; still unclear or declined goes to
/// human review. Recording never sanctions and never withholds
/// help; a related case must be the monitor's own report.
/// </summary>
public sealed record RecordPatternDialogueCommand(
    string PublicArea,
    string PatternSummary,
    string Question,
    string? Answer,
    PatternDialogueOutcome Outcome,
    Guid? RelatedCaseId = null);

public sealed record RecordPatternDialogueResponse(
    Guid RecordId,
    bool NeedsHumanReview,
    string Message);

public sealed class RecordPatternDialogueHandler(
    IPatternDialogueLog dialogues,
    ICareCaseRepository cases,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<RecordPatternDialogueResponse>> HandleAsync(
        RecordPatternDialogueCommand command,
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current,
            Scopes.CasesReport,
            ActorRole.Monitor, ActorRole.Provider);
        if (authorized.IsFailure)
            return Result.Failure<RecordPatternDialogueResponse>(
                authorized.Error);

        if (command.RelatedCaseId is { } caseId)
        {
            var related = await cases.GetByIdAsync(caseId, cancellationToken);
            // Same not-found for unknown and for another
            // household's report: the record never attaches
            // to a case the monitor does not own.
            if (related is null || !related.IsReporter(current.ActorId))
                return Result.Failure<RecordPatternDialogueResponse>(
                    ApplicationErrors.NotFound("Case"));
        }

        var record = PatternDialogueRecord.Record(
            current.ActorId, command.PublicArea, command.PatternSummary,
            command.Question, command.Answer, command.Outcome,
            command.RelatedCaseId, clock.UtcNow);
        if (record.IsFailure)
            return Result.Failure<RecordPatternDialogueResponse>(record.Error);

        await dialogues.AppendAsync(record.Value, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(new RecordPatternDialogueResponse(
            record.Value.Id,
            record.Value.NeedsHumanReview,
            record.Value.NeedsHumanReview
                ? "Diálogo registrado. El patrón persiste tras "
                    + "la conversación, así que pasa a revisión "
                    + "humana; mientras tanto la ayuda sigue "
                    + "normal, sin sanción automática."
                : "Diálogo registrado y patrón explicado: "
                    + "queda cerrado, sin revisión ni "
                    + "consecuencia."));
    }
}

/// <summary>
/// Human-review queue for patterns that persisted after the
/// dialogue (Arlex, 2027-01-02, spec v4.12). Coordinator /
/// Administrator only: the queue carries the monitor's own
/// words, so it never opens to volunteers.
/// </summary>
public sealed record PatternReviewItem(
    Guid RecordId,
    Guid MonitorActorId,
    string PublicArea,
    string PatternSummary,
    string Question,
    string? Answer,
    string Outcome,
    Guid? RelatedCaseId,
    DateTimeOffset RecordedAt);

public sealed class ListPatternReviewsHandler(
    IPatternDialogueLog dialogues,
    ICurrentActor current)
{
    public async Task<Result<IReadOnlyList<PatternReviewItem>>> HandleAsync(
        int limit = 50, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current,
            Scopes.CoordinationManage, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<IReadOnlyList<PatternReviewItem>>(
                authorized.Error);

        var pending = await dialogues.ListPendingHumanReviewAsync(
            Math.Clamp(limit, 1, 100), cancellationToken);
        return Result.Success<IReadOnlyList<PatternReviewItem>>(
            pending.Select(r => new PatternReviewItem(
                r.Id, r.MonitorActorId, r.PublicArea,
                r.PatternSummary, r.Question, r.Answer,
                r.Outcome.ToString(), r.RelatedCaseId,
                r.RecordedAt)).ToList());
    }
}
