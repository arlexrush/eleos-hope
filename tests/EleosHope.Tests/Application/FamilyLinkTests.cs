using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Enums;
using Microsoft.Extensions.Options;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Vínculo monitor-familia (Arlex, 2027-01-01, spec v4.0): the
/// agent asks the monitor their link with the family. If family
/// members already reported the same event, Eleos sums the
/// external monitor's requirements into the family's report,
/// tells them it was added, and informs them only of the outcome
/// of their own report — no family details, exact point or
/// household variables, and no access to the case. A verified
/// bound member still unifies with access.
/// </summary>
public class FamilyLinkTests
{
    private static readonly DateTimeOffset Now =
        new(2027, 1, 1, 9, 34, 0, TimeSpan.Zero);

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

        public GetFamilyContributionResultHandler ResultFor(Guid actorId) => new(
            Cases,
            new FakeCurrentActor(actorId, ActorRole.Monitor, Scopes.CasesReadOwn));
    }

    private static CreateCaseCommand FamilyReport(
        FamilyLink? link, NeedInput[]? needs = null,
        double lat = 39.5028, int people = 4,
        IncidentVariableInput[]? variables = null) => new(
        lat, -0.4186, "Benimàmet", people, UrgencyLevel.High,
        ConsentStatus.Granted,
        needs ?? [new NeedInput(NeedType.Food, 4)],
        [],
        Layer: IncidentLayer.Family,
        EventType: IncidentEventType.HouseholdWithoutFood,
        Language: "es",
        Variables: variables ??
        [
            new IncidentVariableInput("householdSize", NumberValue: 4),
            new IncidentVariableInput("hasMinors", BoolValue: true),
        ],
        FamilyLink: link);

    [Fact]
    public async Task FamilyReport_WithoutLink_IsRefusedWithTheQuestion()
    {
        var world = new World();
        var result = await world.HandlerFor(Guid.NewGuid())
            .HandleAsync(FamilyReport(link: null));

        Assert.True(result.IsFailure);
        Assert.Equal("case.family_link_required", result.Error.Code);
        Assert.Empty(world.Cases.Store);
    }

    [Fact]
    public async Task Neighbor_RequirementsSummedIntoFamilyReport_RedactedAnswer()
    {
        var world = new World();
        var mother = Guid.NewGuid();
        var neighbor = Guid.NewGuid();
        var first = await world.HandlerFor(mother)
            .HandleAsync(FamilyReport(FamilyLink.HouseholdMember));
        Assert.True(first.IsSuccess);
        Assert.Equal(FamilyLink.HouseholdMember, first.Value.FamilyLink);

        var second = await world.HandlerFor(neighbor).HandleAsync(FamilyReport(
            FamilyLink.Neighbor,
            needs: [new NeedInput(NeedType.Transport, 1)],
            lat: 39.50283, people: 2,
            variables:
            [
                new IncidentVariableInput("householdSize", NumberValue: 4),
            ]));

        Assert.True(second.IsSuccess);
        Assert.True(second.Value.AddedToFamilyReport);
        Assert.False(second.Value.Unified);
        Assert.Equal("added_to_family_report", second.Value.Logistics.State);
        // Redacted: no family case id, his own echo only — people
        // count and variables are his, never the household's.
        Assert.NotEqual(first.Value.CaseId, second.Value.CaseId);
        Assert.Equal(2, second.Value.PublicView.PeopleCount);
        Assert.Single(second.Value.Variables);
        Assert.Single(second.Value.RemainingNeeds);
        var standing = Assert.Single(world.Cases.Store.Values);
        Assert.Contains(standing.Needs, n => n.Type == NeedType.Transport);
        Assert.False(standing.IsReporter(neighbor));
        // His variables did not rewrite the household's.
        Assert.Contains(standing.Variables, v => v.Key == "hasMinors");
    }

    [Fact]
    public async Task Contributor_LearnsOnlyOwnOutcome_NeverTheCase()
    {
        var world = new World();
        var mother = Guid.NewGuid();
        var external = Guid.NewGuid();
        var first = await world.HandlerFor(mother)
            .HandleAsync(FamilyReport(FamilyLink.HouseholdMember));
        var second = await world.HandlerFor(external).HandleAsync(FamilyReport(
            FamilyLink.ExternalMonitor,
            needs: [new NeedInput(NeedType.Blanket, 2)], lat: 39.50283));
        var contributionId = second.Value.ContributionId!.Value;

        var inCourse = await world.ResultFor(external)
            .HandleAsync(new GetFamilyContributionResultQuery(contributionId));
        Assert.True(inCourse.IsSuccess);
        Assert.Equal("added_to_family_report", inCourse.Value.ResultState);
        Assert.Equal(FamilyLink.ExternalMonitor, inCourse.Value.Link);

        // Another actor with the id learns nothing.
        var stranger = await world.ResultFor(Guid.NewGuid())
            .HandleAsync(new GetFamilyContributionResultQuery(contributionId));
        Assert.True(stranger.IsFailure);

        // And the family's case itself stays closed to him.
        var status = await new GetCaseStatusHandler(
                world.Cases, new FakeCommitmentRepository(),
                new FakeProviderRepository(), new FakeActorRepository(),
                world.Clock,
                new FakeCurrentActor(
                    external, ActorRole.Monitor, Scopes.CasesReadOwn),
                Options.Create(new CoverageOptions()))
            .HandleAsync(new GetCaseStatusQuery(first.Value.CaseId));
        Assert.True(status.IsFailure);

        // Closed: only that it closed, never the outcome text.
        var standing = world.Cases.Store[first.Value.CaseId];
        Assert.True(standing.Close(
            "familia atendida en su domicilio", null).IsSuccess);
        var closed = await world.ResultFor(external)
            .HandleAsync(new GetFamilyContributionResultQuery(contributionId));
        Assert.True(closed.IsSuccess);
        Assert.Equal("closed", closed.Value.ResultState);
        Assert.DoesNotContain("domicilio", closed.Value.Message);
    }

    [Fact]
    public async Task NearbyExternal_DoubtfulRelation_StillStandsAloneFlagged()
    {
        var world = new World();
        await world.HandlerFor(Guid.NewGuid())
            .HandleAsync(FamilyReport(FamilyLink.HouseholdMember));

        // ~150 m away: possibly another household, link or not.
        var second = await world.HandlerFor(Guid.NewGuid()).HandleAsync(
            FamilyReport(FamilyLink.Neighbor, lat: 39.50415));

        Assert.True(second.IsSuccess);
        Assert.False(second.Value.AddedToFamilyReport);
        Assert.NotNull(second.Value.PossibleDuplicateOfCaseId);
        Assert.Equal(2, world.Cases.Store.Count);
    }

    [Fact]
    public async Task ExternalFirstReport_StandsAsOwnCase_WithDeclaredLink()
    {
        var world = new World();
        var neighbor = Guid.NewGuid();
        var result = await world.HandlerFor(neighbor)
            .HandleAsync(FamilyReport(FamilyLink.Neighbor));

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.AddedToFamilyReport);
        var standing = Assert.Single(world.Cases.Store.Values);
        Assert.True(standing.IsReporter(neighbor));
        Assert.Equal(
            FamilyLink.Neighbor,
            standing.Reporters.Single(r => r.ActorId == neighbor).Link);
    }
}
