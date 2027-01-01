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
        IncidentEventType type = IncidentEventType.HouseholdWithoutFood,
        FamilyLink? link = FamilyLink.HouseholdMember) => new(
        lat, lon, area, 4, UrgencyLevel.High, ConsentStatus.Granted,
        needs ?? [new NeedInput(NeedType.Food, 4)],
        [],
        Layer: IncidentLayer.Family, EventType: type, Language: "es",
        Variables: variables ??
        [
            new IncidentVariableInput("householdSize", NumberValue: 4),
            new IncidentVariableInput("hasMinors", BoolValue: true),
        ], FamilyLink: link);

    [Fact]
    public async Task SecondMemberUnverified_RequirementsAdded_NoAccessGranted()
    {
        // Copilot review PR #64 + vínculo monitor-familia (Arlex,
        // 2027-01-01): proximity and a declared HouseholdMember
        // link never grant access to another household's report,
        // but the requirements are summed into the family's
        // report from outside instead of duplicating the incident.
        var world = new World();
        var mother = Guid.NewGuid();
        var father = Guid.NewGuid();
        var first = await world.HandlerFor(mother).HandleAsync(HouseholdFood());
        Assert.True(first.IsSuccess);

        var second = await world.HandlerFor(father).HandleAsync(HouseholdFood(
            lat: 39.50283, lon: -0.41862,
            needs: [new NeedInput(NeedType.Transport, 1)]));

        Assert.True(second.IsSuccess);
        Assert.False(second.Value.Unified);
        Assert.True(second.Value.AddedToFamilyReport);
        Assert.NotNull(second.Value.ContributionId);
        // No family case id, no household variables: only his echo.
        Assert.NotEqual(first.Value.CaseId, second.Value.CaseId);
        Assert.Equal(second.Value.ContributionId, second.Value.CaseId);
        Assert.Null(second.Value.PossibleDuplicateOfCaseId);
        var standing = Assert.Single(world.Cases.Store.Values);
        Assert.True(standing.IsReporter(mother));
        Assert.False(standing.IsReporter(father));
        Assert.Contains(standing.Needs, n => n.Type == NeedType.Transport);
        var contribution = Assert.Single(standing.ExternalContributions);
        Assert.Equal(father, contribution.ActorId);
        Assert.Equal(FamilyLink.HouseholdMember, contribution.Link);
        // Two audit entries now (spec v4.4): the requirements
        // summed from outside, and the verification question put
        // to the first member. Both, in that order, nothing else.
        Assert.Equal(2, world.Audit.Store.Count);
        Assert.Equal(
            CaseUnificationDecision.ExternalContributionAdded,
            world.Audit.Store[0].Decision);
        Assert.Equal(
            CaseUnificationDecision.FamilyMemberVerificationRequested,
            world.Audit.Store[1].Decision);
    }

    [Fact]
    public async Task VerifiedReporterSameHousehold_UnifiesNeedsAndVariables()
    {
        var world = new World();
        var mother = Guid.NewGuid();
        var first = await world.HandlerFor(mother).HandleAsync(HouseholdFood(
            needs: [new NeedInput(NeedType.Food, 4, "sin lactosa")]));
        Assert.True(first.IsSuccess);
        Assert.False(first.Value.Unified);

        var second = await world.HandlerFor(mother).HandleAsync(HouseholdFood(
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
        var standing = Assert.Single(world.Cases.Store.Values);
        Assert.Equal(2, standing.Needs.Count);
        // Restored assertions (Copilot review, PR #70): the
        // repeated need keeps the larger quantity and both
        // notes; the new need arrives whole.
        var food = standing.Needs.Single(n => n.Type == NeedType.Food);
        Assert.Equal(6, food.Quantity);
        Assert.Contains("sin lactosa", food.Note);
        Assert.Contains("sin gluten", food.Note);
        var transport = standing.Needs.Single(
            n => n.Type == NeedType.Transport);
        Assert.Equal(1, transport.Quantity);
        Assert.Contains(standing.Variables, v => v.Key == "daysOfMargin");
        var audit = Assert.Single(world.Audit.Store);
        Assert.Equal(1, audit.AddedNeeds);
        Assert.Equal(1, audit.UpdatedNeeds);
        Assert.Equal(CaseUnificationDecision.Unified, audit.Decision);
        Assert.Equal(mother, audit.IncomingReporterActorId);
    }

    [Fact]
    public async Task FamilyEventTypeWithoutLayer_StillUnifiesSafely()
    {
        // Copilot review, PR #70: omitting Layer must not skip
        // the family gate or safe unification — the event type
        // itself places the report in the family layer.
        var world = new World();
        var mother = Guid.NewGuid();
        var first = await world.HandlerFor(mother).HandleAsync(
            HouseholdFood() with { Layer = null });
        Assert.True(first.IsSuccess);
        Assert.Equal(IncidentLayer.Family, first.Value.PublicView.Layer);

        var second = await world.HandlerFor(mother).HandleAsync(
            HouseholdFood(needs: [new NeedInput(NeedType.Transport, 1)])
                with { Layer = null });

        Assert.True(second.IsSuccess);
        Assert.True(second.Value.Unified);
        Assert.Equal(first.Value.CaseId, second.Value.CaseId);
        Assert.Single(world.Cases.Store.Values);

        // And without the link it is still refused, Layer or not.
        var refused = await world.HandlerFor(Guid.NewGuid()).HandleAsync(
            HouseholdFood(link: null) with { Layer = null });
        Assert.True(refused.IsFailure);
        Assert.Equal("case.family_link_required", refused.Error.Code);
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
        var reporter = Guid.NewGuid();
        await world.HandlerFor(reporter).HandleAsync(HouseholdFood());

        var second = await world.HandlerFor(reporter).HandleAsync(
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
        var reporter = Guid.NewGuid();
        await world.HandlerFor(reporter).HandleAsync(HouseholdFood());

        var second = await world.HandlerFor(reporter).HandleAsync(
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
        var father = mother; // verified reporter bound to the case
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
