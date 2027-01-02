using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Cases;

/// <summary>
/// Aggregated zone data for pattern detection (Arlex,
/// 2027-01-02, spec v4.12; zone identity and disclosure
/// controls corrected in v4.13, Copilot PR #90), second
/// anti-fraud step after the daily limits: the agent may look
/// at previous reports in the same zone ONLY in aggregate —
/// counts by resource type, quantities, repetitions per
/// period — never people, never the exact point, never names,
/// never case ids or notes.
///
/// The zone is the pair postal code + neighbourhood name
/// (Arlex, 2027-01-02): together they leave no room for
/// doubt, unlike a neighbourhood name alone, which repeats
/// across municipalities. Both are required and both filter
/// the query in SQL.
///
/// There is no minimum number of reports gating the whole
/// answer (Arlex, 2027-01-02: nothing taken for granted) —
/// the zone total is always reported. What protects a home
/// is disclosure control on every released breakdown: a
/// subgroup backed by fewer than <see cref="SmallCellThreshold"/>
/// reports is suppressed (a rare need type in a six-report
/// zone would otherwise expose one household's exact
/// quantity), with complementary suppression — when exactly
/// one cell of a breakdown is suppressed, the smallest shown
/// cell is suppressed too, so the total cannot reconstruct
/// the hidden cell by subtraction. Person-shaped figures
/// (distinct monitors, distinct days, average people) are
/// likewise withheld below the threshold; the caller's own
/// report count is their own data and always shown.
///
/// An anti-pattern only justifies asking the monitor in
/// dialogue; it never denies today's help and never sanctions
/// anyone. The dialogue is recorded with
/// <see cref="RecordPatternDialogueHandler"/>; human review
/// happens only when the pattern persists after it.
/// </summary>
public sealed record ZonePatternDataQuery(
    string PublicArea,
    string PostalCode,
    int PeriodDays = 30);

public sealed record ZoneNeedAggregate(
    string NeedType,
    int ReportCount,
    int TotalQuantity,
    double AverageQuantityPerReport,
    double ShareOfReportsPercent);

/// <summary>One period bucket; <see cref="ReportCount"/> is
/// null when the cell is suppressed for disclosure control.</summary>
public sealed record ZonePeriodBucket(
    string Label,
    int? ReportCount);

public sealed record ZonePatternDataResponse(
    string PublicArea,
    string PostalCode,
    int PeriodDays,
    string Message,
    int TotalReports,
    int? DistinctMonitors,
    int? DistinctDaysWithReports,
    int OwnReportsInZone,
    double? AveragePeoplePerReport,
    IReadOnlyList<ZonePeriodBucket> Periods,
    IReadOnlyList<ZoneNeedAggregate> Needs,
    IReadOnlyDictionary<string, int> EventTypes,
    bool BreakdownsSuppressed,
    string Guidance);

public sealed class GetZonePatternDataHandler(
    ICareCaseRepository cases,
    IClock clock,
    ICurrentActor current)
{
    /// <summary>A breakdown cell backed by fewer reports than
    /// this is suppressed, with complementary suppression of
    /// the smallest shown cell when exactly one cell hides
    /// (Copilot PR #90). Not a gate on the whole answer: the
    /// zone total is always reported (Arlex, 2027-01-02).</summary>
    public const int SmallCellThreshold = 5;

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
        // Postal code + neighbourhood name together identify
        // the zone with no room for doubt (Arlex, 2027-01-02);
        // either one alone is refused, never guessed.
        var postalCode = query.PostalCode?.Trim()
            .Replace(" ", string.Empty).ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(area)
            || string.IsNullOrWhiteSpace(postalCode)
            || postalCode.Length > 20)
            return Result.Failure<ZonePatternDataResponse>(
                ApplicationErrors.Validation(
                    "Public area (neighbourhood name) and postal "
                    + "code are both required: together they "
                    + "identify the zone."));

        var periodDays = Math.Clamp(query.PeriodDays, 7, 90);
        var now = clock.UtcNow;
        var since = now.AddDays(-periodDays);
        var zone = await cases.ListZonePatternReportsAsync(
            area, postalCode, since, cancellationToken);
        var total = zone.Count;
        var suppressed = false;

        // Period buckets partition the total. The newest
        // bucket has no upper bound: a report made right now
        // belongs to it (Copilot PR #90, already corrected).
        (string Label, int Count) Bucket(
            string label, double fromDaysAgo, double toDaysAgo) =>
            (label, zone.Count(c =>
                c.ReportedAt >= now.AddDays(-fromDaysAgo)
                && (toDaysAgo == 0
                    || c.ReportedAt < now.AddDays(-toDaysAgo))));
        var periodCells = new List<(string Label, int Count)>
        {
            Bucket("last7Days", 7, 0),
        };
        if (periodDays > 7)
            periodCells.Add(Bucket(
                "days8To30", Math.Min(periodDays, 30), 7));
        if (periodDays > 30)
            periodCells.Add(Bucket("days31To90", periodDays, 30));
        var periodHidden = SuppressCells(
            periodCells.Select(c => c.Count).ToList());
        suppressed |= periodHidden.Any(h => h);
        var periods = periodCells
            .Select((c, i) => new ZonePeriodBucket(
                c.Label, periodHidden[i] ? null : c.Count))
            .ToList();

        // Need breakdown: a need type backed by few reports is
        // omitted entirely — naming it would already point at
        // the household — quantity and all.
        var needCells = zone
            .SelectMany(c => c.Needs.Select(n => (Case: c, Need: n)))
            .GroupBy(x => x.Need.Type)
            .Select(g => new
            {
                Type = g.Key,
                ReportCount = g.Select(x => x.Case).Distinct().Count(),
                TotalQuantity = g.Sum(x => x.Need.Quantity),
                Average = g.Average(x => (double)x.Need.Quantity),
            })
            .OrderByDescending(n => n.ReportCount)
            .ThenBy(n => n.Type.ToString())
            .ToList();
        var needHidden = SuppressCells(
            needCells.Select(n => n.ReportCount).ToList(),
            singleCellStillSensitive: true);
        suppressed |= needHidden.Any(h => h);
        var needs = needCells
            .Where((_, i) => !needHidden[i])
            .Select(n => new ZoneNeedAggregate(
                n.Type.ToString(),
                n.ReportCount,
                n.TotalQuantity,
                Math.Round(n.Average, 1),
                Math.Round(100.0 * n.ReportCount / total, 1)))
            .ToList();

        var eventCells = zone
            .GroupBy(c => c.EventType.ToString())
            .Select(g => (Type: g.Key, Count: g.Count()))
            .OrderByDescending(e => e.Count)
            .ThenBy(e => e.Type)
            .ToList();
        var eventHidden = SuppressCells(
            eventCells.Select(e => e.Count).ToList(),
            singleCellStillSensitive: true);
        suppressed |= eventHidden.Any(h => h);
        var eventTypes = eventCells
            .Where((_, i) => !eventHidden[i])
            .ToDictionary(e => e.Type, e => e.Count);

        // Every reporter counts (Copilot PR #90): the first
        // reporter plus verified co-reporters of unified
        // household reports, for the distinct count and for
        // the caller's own reports alike.
        static IEnumerable<Guid> ReportersOf(ZonePatternReportRow row) =>
            row.CoReporterActorIds.Append(row.ReportedByActorId);
        var personFiguresShown = total >= SmallCellThreshold;

        return Result.Success(new ZonePatternDataResponse(
            area, postalCode, periodDays,
            Message: total == 0
                ? "Sin reportes en esta zona (código postal y "
                    + "barrio) y periodo. No se da nada por "
                    + "hecho: la ausencia de agregado nunca "
                    + "frena la ayuda."
                : suppressed
                    ? "Agregado de la zona pedida (código postal "
                        + "y barrio). Algunos desgloses con "
                        + "pocos reportes detrás se suprimen "
                        + "para no señalar un hogar."
                    : "Agregado de la zona pedida (código postal "
                        + "y barrio).",
            TotalReports: total,
            DistinctMonitors: personFiguresShown
                ? zone.SelectMany(ReportersOf).Distinct().Count()
                : null,
            DistinctDaysWithReports: personFiguresShown
                ? zone.Select(c => c.ReportedAt.UtcDateTime.Date)
                    .Distinct().Count()
                : null,
            OwnReportsInZone: zone.Count(
                c => ReportersOf(c).Contains(current.ActorId)),
            AveragePeoplePerReport: personFiguresShown
                ? Math.Round(zone.Average(c => (double)c.PeopleCount), 1)
                : null,
            Periods: periods,
            Needs: needs,
            EventTypes: eventTypes,
            BreakdownsSuppressed: suppressed,
            Guidance: GuidanceText));
    }

    /// <summary>
    /// Disclosure control for one breakdown (Copilot PR #90):
    /// cells backed by 1..<see cref="SmallCellThreshold"/>-1
    /// reports hide; zero cells show (they point at nobody).
    /// When exactly one cell hides, the smallest shown cell
    /// hides too (complementary suppression), so subtracting
    /// the shown cells from the released total cannot
    /// reconstruct the hidden one. A lone period bucket just
    /// restates the released total and shows; a lone need or
    /// event type still hides, because naming it is itself
    /// the disclosure.
    /// </summary>
    private static bool[] SuppressCells(
        IReadOnlyList<int> counts,
        bool singleCellStillSensitive = false)
    {
        var hidden = counts
            .Select(c => c > 0 && c < SmallCellThreshold)
            .ToArray();
        if (counts.Count == 1 && !singleCellStillSensitive)
            return [false];
        if (hidden.Count(h => h) == 1 && counts.Count > 1)
        {
            var smallestShown = counts
                .Select((count, index) => (count, index))
                .Where(x => !hidden[x.index])
                .OrderBy(x => x.count)
                .First().index;
            hidden[smallestShown] = true;
        }
        return hidden;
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
