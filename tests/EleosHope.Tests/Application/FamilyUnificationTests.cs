using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Domain.Audit.Enums;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Enums;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Slice 3 of the ontology (Arlex, 2027-01-01): family layer
/// complete. A household self-reports through one member; if several
/// members report the same event with different needs, the server
/// unifies every need into one report — never duplicating, never
/// losing, never merging distinct households. A doubtful relation
/// merges nothing and is flagged. Every decision is audited.
/// </summary>
public class FamilyUnificationTests
{
    private static readonly DateTimeOffset Now =
        new(2027, 1, 1, 2, 14, 0, TimeSpan.Zero);

    private sealed class World
    {
        public FakeCareCaseRepository Cases { get; } = new();
        public FakeCaseUnificationAuditLog Audit { get; } = new();
        public FakeEventPublisher Events { get; } = new();
        public FakeClock Clock { get; } = new(Now);

        public CreateCaseHandler HandlerFor(Guid actorId) => new(
            Cases, new FakeUnitOfWork(), Events, Clock,
            new FakeCurrentActor(actorId, ActorRole.Monitor, Scopes.CasesReport),
            Audit);
    }

    private static CreateCaseCommand HouseholdFood(
        double lat = 39.5028, double lon = -0.4186, string area = "Benimàmet",
        NeedInput[]? needs = null, IncidentVariableInput[]? variables = null,
        IncidentEventType type = IncidentEventType.HouseholdWithoutFood) => new(
        lat, lon, area, 4, UrgencyLevel.High, ConsentStatus.Granted,
        needs ?? [new NeedInput(NeedType.Food, 4)],
        [],
        Layer: IncidentLayer.Family, EventType: type, Language: "es",
        Variables: variables ??
        [
            new IncidentVariableInput("householdSize", NumberValue: 4),
            new IncidentVariableInput("hasMinors", BoolValue: true),
        ]);

    [Fact]
    public async Task SecondMemberSameHousehold_UnifiesNeedsAndVariables()
    {
        var world = new World();
        var mother = Guid.NewGuid();
        var father = Guid.NewGuid();

        var first = await world.HandlerFor(mother).HandleAsync(HouseholdFood());
        Assert.True(first.IsSuccess);
        Assert.False(first.Value.Unified);

        // Same home (GPS a few metres apart), same type, different
        // needs: transport and accompaniment join the food need.
        var second = await world.HandlerFor(father).HandleAsync(HouseholdFood(
            lat: 39.50283, lon: -0.41862,
            needs:
            [
                new NeedInput(NeedType.Transport, 1),
                new NeedInput(NeedType.Food, 6, "sin gluten"),
            ],
            variables:
            [
                new IncidentVariableInput("householdSize", NumberValue: 4),
                new IncidentVariableInput("daysOfMargin", NumberValue: 1),
            ]));

        Assert.True(second.IsSuccess);
        Assert.True(second.Value.Unified);
        Assert.Equal(first.Value.CaseId, second.Value.CaseId);
        Assert.Equal("unified", second.Value.Logistics.State);

        var standing = Assert.Single(world.Cases.Store.Values);
        // No need lost, none duplicated: food keeps the larger
        // quantity and both notes, transport was added.
        Assert.Equal(2, standing.Needs.Count);
        var food = Assert.Single(standing.Needs, n => n.Type == NeedType.Food);
        Assert.Equal(6, food.Quantity);
        Assert.Contains("sin gluten", food.Note);
        Assert.Contains(standing.Needs, n => n.Type == NeedType.Transport);
        // Variables unified too.
        Assert.Contains(standing.Variables, v => v.Key == "daysOfMargin");
        Assert.Contains(standing.Variables, v => v.Key == "hasMinors");
        // Both members stay reporters of the one report.
        Assert.True(standing.IsReporter(mother));
        Assert.True(standing.IsReporter(father));

        var audit = Assert.Single(world.Audit.Store);
        Assert.Equal(CaseUnificationDecision.Unified, audit.Decision);
        Assert.Equal(standing.Id, audit.CaseId);
        Assert.Null(audit.RelatedCaseId);
        Assert.Equal(father, audit.IncomingReporterActorId);
        Assert.Equal(1, audit.AddedNeeds);
        Assert.Equal(1, audit.UpdatedNeeds);
        Assert.Equal(1, audit.AddedVariables);
    }

    [Fact]
    public async Task NearbyDifferentHousehold_DoesNotMerge_Flagged()
    {
        var world = new World();
        var first = await world.HandlerFor(Guid.NewGuid())
            .HandleAsync(HouseholdFood());
        Assert.True(first.IsSuccess);

        // ~150 m away: same street, plausibly another household.
        var second = await world.HandlerFor(Guid.NewGuid()).HandleAsync(
            HouseholdFood(lat: 39.50415));

        Assert.True(second.IsSuccess);
        Assert.False(second.Value.Unified);
        Assert.Equal(first.Value.CaseId, second.Value.PossibleDuplicateOfCaseId);
        Assert.Equal(2, world.Cases.Store.Count);
        var flagged = world.Cases.Store[second.Value.CaseId];
        Assert.Equal(first.Value.CaseId, flagged.PossibleDuplicateOfCaseId);

        var audit = Assert.Single(world.Audit.Store);
        Assert.Equal(
            CaseUnificationDecision.FlaggedPossibleDuplicate, audit.Decision);
        Assert.Equal(second.Value.CaseId, audit.CaseId);
        Assert.Equal(first.Value.CaseId, audit.RelatedCaseId);
    }

    [Fact]
    public async Task SameHomeDifferentFamilyType_DoesNotMerge_Flagged()
    {
        var world = new World();
        await world.HandlerFor(Guid.NewGuid()).HandleAsync(HouseholdFood());

        var second = await world.HandlerFor(Guid.NewGuid()).HandleAsync(
            HouseholdFood(
                type: IncidentEventType.HouseholdEmergency,
                needs: [new NeedInput(NeedType.Presence, 1)],
                variables:
                [
                    new IncidentVariableInput(
                        "whatHappened", TextValue: "supply_cut"),
                ]));

        Assert.True(second.IsSuccess);
        Assert.False(second.Value.Unified);
        Assert.NotNull(second.Value.PossibleDuplicateOfCaseId);
        Assert.Equal(2, world.Cases.Store.Count);
    }

    [Fact]
    public async Task ContradictoryHouseholdSize_DoesNotMerge()
    {
        var world = new World();
        await world.HandlerFor(Guid.NewGuid()).HandleAsync(HouseholdFood());

        var second = await world.HandlerFor(Guid.NewGuid()).HandleAsync(
            HouseholdFood(variables:
            [
                new IncidentVariableInput("householdSize", NumberValue: 9),
            ]));

        Assert.True(second.IsSuccess);
        Assert.False(second.Value.Unified);
        Assert.NotNull(second.Value.PossibleDuplicateOfCaseId);
    }

    [Fact]
    public async Task ConflictingVariable_KeepsStandingValue_Audited()
    {
        var world = new World();
        await world.HandlerFor(Guid.NewGuid()).HandleAsync(HouseholdFood());

        var second = await world.HandlerFor(Guid.NewGuid()).HandleAsync(
            HouseholdFood(variables:
            [
                new IncidentVariableInput("householdSize", NumberValue: 5),
                new IncidentVariableInput(
                    "dietaryRestrictions", TextValue: "sin gluten"),
            ]));

        Assert.True(second.Value.Unified);
        var standing = Assert.Single(world.Cases.Store.Values);
        Assert.Equal(4, standing.Variables
            .Single(v => v.Key == "householdSize").NumberValue);
        Assert.Contains(standing.Variables, v => v.Key == "dietaryRestrictions");
        var audit = Assert.Single(world.Audit.Store);
        Assert.Equal("householdSize", audit.ConflictingVariableKeys);
    }

    [Fact]
    public async Task OldReportOutsideWindow_DoesNotMergeOrFlag()
    {
        var world = new World();
        await world.HandlerFor(Guid.NewGuid()).HandleAsync(HouseholdFood());
        world.Clock.UtcNow = Now + FamilyReportUnification.Window
            + TimeSpan.FromHours(1);

        var second = await world.HandlerFor(Guid.NewGuid())
            .HandleAsync(HouseholdFood());

        Assert.True(second.IsSuccess);
        Assert.False(second.Value.Unified);
        Assert.Null(second.Value.PossibleDuplicateOfCaseId);
        Assert.Equal(2, world.Cases.Store.Count);
        Assert.Empty(world.Audit.Store);
    }

    [Fact]
    public async Task IndividualLayer_NeverUnifies()
    {
        var world = new World();
        CreateCaseCommand Individual() => new(
            39.5028, -0.4186, "Benimàmet", 1, UrgencyLevel.Medium,
            ConsentStatus.Granted, [new NeedInput(NeedType.Food, 1)], [],
            Layer: IncidentLayer.Individual,
            EventType: IncidentEventType.FoodWater, Language: "es");

        await world.HandlerFor(Guid.NewGuid()).HandleAsync(Individual());
        var second = await world.HandlerFor(Guid.NewGuid())
            .HandleAsync(Individual());

        Assert.False(second.Value.Unified);
        Assert.Equal(2, world.Cases.Store.Count);
        Assert.Empty(world.Audit.Store);
    }

    [Fact]
    public async Task UnifiedReporter_SeesTheStandingCaseInConsole()
    {
        var world = new World();
        var mother = Guid.NewGuid();
        var father = Guid.NewGuid();
        await world.HandlerFor(mother).HandleAsync(HouseholdFood());
        var second = await world.HandlerFor(father).HandleAsync(HouseholdFood(
            needs: [new NeedInput(NeedType.Transport, 1)]));
        Assert.True(second.Value.Unified);

        var list = await new ListMyIncidentsHandler(
                world.Cases, new FakeCommitmentRepository(),
                new FakeProviderRepository(), world.Clock,
                new FakeCurrentActor(
                    father, ActorRole.Monitor, Scopes.CasesReadOwn))
            .HandleAsync(new ListMyIncidentsQuery());

        Assert.True(list.IsSuccess);
        var card = Assert.Single(list.Value.Active);
        Assert.Equal(second.Value.CaseId, card.CaseId);
        Assert.Equal("monitor", card.MyRole);
        Assert.NotNull(card.Variables);
    }
}
