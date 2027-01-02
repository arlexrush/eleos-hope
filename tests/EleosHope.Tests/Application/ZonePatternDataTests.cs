using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Aggregated zone data for pattern detection (Arlex,
/// 2027-01-02, spec v4.12; v4.13 Copilot PR #90): previous
/// reports of the same zone in aggregate only — counts by
/// resource type, quantities, repetitions per period. The
/// zone is postal code + neighbourhood name together, there
/// is no minimum gating the answer, and small breakdown
/// cells are suppressed with complementary suppression so a
/// subgroup cannot betray a home. An anti-pattern only
/// justifies asking the monitor
/// in dialogue, never denying today's help; question and
/// answer are recorded, and human review happens only when
/// the pattern persists after the dialogue.
/// </summary>
public class ZonePatternDataTests
{
    private static readonly DateTimeOffset Now =
        new(2027, 1, 2, 1, 30, 0, TimeSpan.Zero);

    private sealed class World
    {
        public FakeCareCaseRepository Cases { get; } = new();
        public FakePatternDialogueLog Dialogues { get; } = new();
        public FakeClock Clock { get; } = new(Now);
        public Guid Monitor { get; } = Guid.NewGuid();

        public GetZonePatternDataHandler ZoneFor(
            Guid actorId, params string[] scopes) => new(
            Cases, Clock,
            new FakeCurrentActor(actorId, ActorRole.Monitor,
                scopes.Length > 0 ? scopes : [Scopes.SituationReadAggregate]));

        public RecordPatternDialogueHandler RecordFor(Guid actorId) => new(
            Dialogues, Cases, new FakeUnitOfWork(), Clock,
            new FakeCurrentActor(actorId, ActorRole.Monitor,
                Scopes.CasesReport));

        public ListPatternReviewsHandler ReviewsFor(
            ActorRole role, params string[] scopes) => new(
            Dialogues,
            new FakeCurrentActor(Guid.NewGuid(), role, scopes));

        public CareCase Seed(
            Guid reporter, string area, DateTimeOffset reportedAt,
            int people = 2, string postal = "46035",
            params (NeedType Type, int Quantity)[] needs)
        {
            var careCase = CareCase.Report(
                reporter,
                GeoPoint.Create(39.5028, -0.4186).Value,
                PublicLocation.Create(area).Value,
                people, Urgency.Of(UrgencyLevel.High),
                Consent.Granted(), reportedAt,
                territory: Territory.Create(
                    postalCode: postal).Value).Value;
            foreach (var (type, quantity) in needs)
                Assert.True(careCase.AddNeed(type, quantity).IsSuccess);
            Cases.Store[careCase.Id] = careCase;
            return careCase;
        }

        public void SeedZone(int reports, string area = "Benimàmet",
            string postal = "46035")
        {
            for (var i = 0; i < reports; i++)
                Seed(i == 0 ? Monitor : Guid.NewGuid(), area,
                    Now.AddDays(-i), postal: postal,
                    needs: [(NeedType.Food, 6), (NeedType.Water, 6)]);
        }
    }

    [Fact]
    public async Task NoMinimum_TotalAlwaysShown_BreakdownsSuppressed()
    {
        // Arlex, 2027-01-02: no minimum gating the answer,
        // nothing taken for granted — the total shows even
        // below the small-cell threshold, while every
        // breakdown backed by those few reports is suppressed
        // so no household is singled out.
        var world = new World();
        world.SeedZone(GetZonePatternDataHandler.SmallCellThreshold - 1);

        var result = await world.ZoneFor(world.Monitor)
            .HandleAsync(new ZonePatternDataQuery("Benimàmet", "46035"));

        Assert.True(result.IsSuccess);
        Assert.Equal(4, result.Value.TotalReports);
        Assert.Equal(1, result.Value.OwnReportsInZone);
        Assert.Null(result.Value.DistinctMonitors);
        Assert.Null(result.Value.DistinctDaysWithReports);
        Assert.Null(result.Value.AveragePeoplePerReport);
        Assert.Empty(result.Value.Needs);
        Assert.Empty(result.Value.EventTypes);
        Assert.All(result.Value.Periods,
            bucket => Assert.Null(bucket.ReportCount));
        Assert.True(result.Value.BreakdownsSuppressed);
        Assert.Contains("suprimen", result.Value.Message);
    }

    [Fact]
    public async Task Aggregate_CountsQuantitiesAndRepetitions()
    {
        var world = new World();
        world.SeedZone(6);

        var result = await world.ZoneFor(world.Monitor)
            .HandleAsync(new ZonePatternDataQuery(
                "benimàmet", "46035", 30));

        Assert.True(result.IsSuccess);
        var data = result.Value;
        Assert.Equal("46035", data.PostalCode);
        Assert.Equal(6, data.TotalReports);
        Assert.Equal(6, data.DistinctMonitors);
        Assert.Equal(6, data.DistinctDaysWithReports);
        Assert.Equal(1, data.OwnReportsInZone);
        Assert.Equal(2.0, data.AveragePeoplePerReport);
        var food = Assert.Single(data.Needs, n => n.NeedType == "Food");
        Assert.Equal(6, food.ReportCount);
        Assert.Equal(36, food.TotalQuantity);
        Assert.Equal(6.0, food.AverageQuantityPerReport);
        Assert.Equal(100.0, food.ShareOfReportsPercent);
        Assert.Equal(6, data.Periods.Sum(p => p.ReportCount ?? 0));
        Assert.False(data.BreakdownsSuppressed);
        Assert.Contains("nunca se", data.Guidance);
        Assert.Contains("preguntar al monitor", data.Guidance);
    }

    [Fact]
    public async Task SameNeighbourhoodDifferentPostal_NeverMixed()
    {
        // Postal code + neighbourhood name together identify
        // the zone (Arlex, 2027-01-02): identically named
        // areas under another postal code never combine.
        var world = new World();
        world.SeedZone(2, postal: "46035");
        world.SeedZone(4, postal: "46001");

        var result = await world.ZoneFor(world.Monitor)
            .HandleAsync(new ZonePatternDataQuery(
                "Benimàmet", "46035", 30));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.TotalReports);
    }

    [Fact]
    public async Task PostalCodeRequired_NeverGuessed()
    {
        var world = new World();
        world.SeedZone(6);

        var result = await world.ZoneFor(world.Monitor)
            .HandleAsync(new ZonePatternDataQuery("Benimàmet", "  "));

        Assert.True(result.IsFailure);
        Assert.Equal("app.validation", result.Error.Code);
    }

    [Fact]
    public async Task RareNeed_SuppressedWithComplementary()
    {
        // Six reports pass any zone floor, yet one bed report
        // would expose that household's exact quantity; the
        // rare cell hides and the smallest shown cell hides
        // with it, so the total cannot reconstruct either.
        var world = new World();
        world.SeedZone(6);
        var rare = world.Seed(Guid.NewGuid(), "Benimàmet", Now,
            needs: [(NeedType.Bed, 2)]);

        var result = await world.ZoneFor(world.Monitor)
            .HandleAsync(new ZonePatternDataQuery(
                "Benimàmet", "46035", 30));

        Assert.True(result.IsSuccess);
        Assert.Equal(7, result.Value.TotalReports);
        Assert.DoesNotContain(result.Value.Needs,
            n => n.NeedType == "Bed");
        Assert.Single(result.Value.Needs);
        Assert.True(result.Value.BreakdownsSuppressed);
        _ = rare;
    }

    [Fact]
    public async Task CoReporters_CountAsMonitorsAndOwnReports()
    {
        var world = new World();
        CareCase? unified = null;
        for (var i = 0; i < 6; i++)
            unified = world.Seed(Guid.NewGuid(), "Benimàmet",
                Now.AddDays(-i),
                needs: [(NeedType.Food, 6), (NeedType.Water, 6)]);
        Assert.True(unified!.AbsorbFamilyReport(
            world.Monitor, Now, 2, Urgency.Of(UrgencyLevel.High),
            [], [], [], null).IsSuccess);

        var result = await world.ZoneFor(world.Monitor)
            .HandleAsync(new ZonePatternDataQuery(
                "Benimàmet", "46035", 30));

        Assert.True(result.IsSuccess);
        Assert.Equal(7, result.Value.DistinctMonitors);
        Assert.Equal(1, result.Value.OwnReportsInZone);
    }

    [Fact]
    public async Task OldReportsOutsidePeriod_DoNotCount()
    {
        var world = new World();
        world.SeedZone(4);
        world.Seed(Guid.NewGuid(), "Benimàmet", Now.AddDays(-60),
            needs: [(NeedType.Food, 6)]);

        var result = await world.ZoneFor(world.Monitor)
            .HandleAsync(new ZonePatternDataQuery(
                "Benimàmet", "46035", 30));

        Assert.True(result.IsSuccess);
        Assert.Equal(4, result.Value.TotalReports);
    }

    [Fact]
    public async Task WithoutAggregateScope_Forbidden()
    {
        var world = new World();
        world.SeedZone(6);

        var result = await world
            .ZoneFor(world.Monitor, Scopes.CasesReport)
            .HandleAsync(new ZonePatternDataQuery("Benimàmet", "46035"));

        Assert.True(result.IsFailure);
        Assert.Equal("auth.forbidden", result.Error.Code);
    }

    [Fact]
    public async Task DialogueExplained_RecordedClosedNoReview()
    {
        var world = new World();
        var own = world.Seed(world.Monitor, "Benimàmet", Now,
            needs: [(NeedType.Food, 6)]);

        var result = await world.RecordFor(world.Monitor).HandleAsync(
            new RecordPatternDialogueCommand(
                "Benimàmet",
                "Tercera vez esta semana, 6 raciones cada vez.",
                "¿Es la misma familia o son casos distintos?",
                "Es el comedor de la iglesia, cada día gente distinta.",
                PatternDialogueOutcome.Explained, own.Id));

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.NeedsHumanReview);
        var record = Assert.Single(world.Dialogues.Store);
        Assert.Equal(world.Monitor, record.MonitorActorId);
        Assert.Contains("comedor", record.Answer);
        Assert.False(record.NeedsHumanReview);
    }

    [Fact]
    public async Task DialogueUnclearOrDeclined_GoesToHumanReview()
    {
        var world = new World();

        var unclear = await world.RecordFor(world.Monitor).HandleAsync(
            new RecordPatternDialogueCommand(
                "Benimàmet", "Cantidades muy por encima de la zona.",
                "¿Para cuántas personas es en total?",
                "No lo sé exactamente.",
                PatternDialogueOutcome.StillUnclear));
        var declined = await world.RecordFor(world.Monitor).HandleAsync(
            new RecordPatternDialogueCommand(
                "Benimàmet", "Repetición diaria sin variación.",
                "¿Me cuentas cómo se reparte?",
                null,
                PatternDialogueOutcome.MonitorDeclinedToAnswer));

        Assert.True(unclear.Value.NeedsHumanReview);
        Assert.True(declined.Value.NeedsHumanReview);
        Assert.Null(world.Dialogues.Store[1].Answer);

        var queue = await world.ReviewsFor(
                ActorRole.EleosCoordinador, Scopes.CoordinationManage)
            .HandleAsync();
        Assert.True(queue.IsSuccess);
        Assert.Equal(2, queue.Value.Count);
    }

    [Fact]
    public async Task DialogueOnAnotherHouseholdsCase_NotFound()
    {
        var world = new World();
        var other = world.Seed(Guid.NewGuid(), "Benimàmet", Now,
            needs: [(NeedType.Food, 6)]);

        var result = await world.RecordFor(world.Monitor).HandleAsync(
            new RecordPatternDialogueCommand(
                "Benimàmet", "Patrón.", "¿Pregunta?", "Respuesta.",
                PatternDialogueOutcome.Explained, other.Id));

        Assert.True(result.IsFailure);
        Assert.Equal("app.not_found", result.Error.Code);
        Assert.Empty(world.Dialogues.Store);
    }

    [Fact]
    public async Task ReviewQueue_ClosedToVolunteers()
    {
        var world = new World();

        var result = await world.ReviewsFor(
                ActorRole.Monitor, Scopes.CoordinationManage)
            .HandleAsync();

        Assert.True(result.IsFailure);
        Assert.Equal("auth.forbidden", result.Error.Code);
    }

    [Fact]
    public async Task AnswerRequiredUnlessDeclined()
    {
        var world = new World();

        var result = await world.RecordFor(world.Monitor).HandleAsync(
            new RecordPatternDialogueCommand(
                "Benimàmet", "Patrón.", "¿Pregunta?", null,
                PatternDialogueOutcome.Explained));

        Assert.True(result.IsFailure);
        Assert.Equal("pattern_dialogue.answer", result.Error.Code);
        Assert.Empty(world.Dialogues.Store);
    }
}
