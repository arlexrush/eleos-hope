using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Daily resource limits per person (Arlex, 2027-01-02,
/// spec v4.11): food 3 rations, water 3 litres, blanket,
/// clothing and hygiene 1 of each kind, bed or shelter 1
/// combined — per person per day, multiplied by the people
/// the report names. At the limit the resource blocks with a
/// clear message, on creating or updating needs and on
/// accepting a commitment, without exposing the family's
/// figures to external monitors or providers.
/// </summary>
public class ResourceDailyLimitsTests
{
    private static readonly DateTimeOffset Now =
        new(2027, 1, 2, 1, 5, 0, TimeSpan.Zero);

    private sealed class World
    {
        public FakeCareCaseRepository Cases { get; } = new();
        public FakeCaseUnificationAuditLog Audit { get; } = new();
        public FakeEventPublisher Events { get; } = new();
        public FakeClock Clock { get; } = new(Now);

        public CreateCaseHandler HandlerFor(Guid actorId) => new(
            Cases, new FakeUnitOfWork(), Events, Clock,
            new FakeCurrentActor(actorId, ActorRole.Monitor,
                Scopes.CasesReport),
            Audit);
    }

    private static CreateCaseCommand Report(
        int people, params NeedInput[] needs) => new(
        39.5028, -0.4186, "Benimàmet", people, UrgencyLevel.High,
        ConsentStatus.Granted, needs, []);

    private static CreateCaseCommand FamilyReport(
        FamilyLink link, int people, NeedInput[] needs,
        double lat = 39.5028, int? householdSize = null) => new(
        lat, -0.4186, "Benimàmet", people, UrgencyLevel.High,
        ConsentStatus.Granted, needs, [],
        Layer: IncidentLayer.Family,
        EventType: IncidentEventType.HouseholdWithoutFood,
        Language: "es",
        Variables:
        [
            new IncidentVariableInput("householdSize",
                NumberValue: householdSize ?? people),
            new IncidentVariableInput("hasMinors", BoolValue: true),
        ],
        FamilyLink: link);

    [Fact]
    public async Task Create_OverLimit_BlockedWithOwnFigures_NothingStored()
    {
        var world = new World();
        var result = await world.HandlerFor(Guid.NewGuid())
            .HandleAsync(Report(1, new NeedInput(NeedType.Food, 4)));

        Assert.True(result.IsFailure);
        Assert.Equal("case.resource_daily_limit", result.Error.Code);
        Assert.Contains("comida máximo 3 raciones por persona",
            result.Error.Message);
        Assert.Contains("el máximo es 3", result.Error.Message);
        Assert.Contains("suma 4", result.Error.Message);
        Assert.Empty(world.Cases.Store);
        Assert.Empty(world.Events.Published);
    }

    [Fact]
    public async Task Create_LimitMultipliesByPeople_EachKindCounts()
    {
        var world = new World();
        // Two people: double every base, one blanket, one
        // clothing and one hygiene per person.
        var result = await world.HandlerFor(Guid.NewGuid())
            .HandleAsync(Report(2,
                new NeedInput(NeedType.Food, 6),
                new NeedInput(NeedType.Water, 6),
                new NeedInput(NeedType.Blanket, 2),
                new NeedInput(NeedType.Clothing, 2),
                new NeedInput(NeedType.Hygiene, 2)));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Create_DuplicateNeedsAggregateAgainstLimit()
    {
        var world = new World();
        var result = await world.HandlerFor(Guid.NewGuid())
            .HandleAsync(Report(1,
                new NeedInput(NeedType.Food, 2),
                new NeedInput(NeedType.Food, 2)));

        Assert.True(result.IsFailure);
        Assert.Equal("case.resource_daily_limit", result.Error.Code);
        Assert.Empty(world.Cases.Store);
    }

    [Fact]
    public async Task Create_BedAndShelterShareOneSleepingPlace()
    {
        var world = new World();
        var over = await world.HandlerFor(Guid.NewGuid())
            .HandleAsync(Report(2,
                new NeedInput(NeedType.Bed, 1),
                new NeedInput(NeedType.Shelter, 2)));
        Assert.True(over.IsFailure);
        Assert.Equal("case.resource_daily_limit", over.Error.Code);
        Assert.Contains("cama o refugio", over.Error.Message);

        var atLimit = await world.HandlerFor(Guid.NewGuid())
            .HandleAsync(Report(2,
                new NeedInput(NeedType.Bed, 1),
                new NeedInput(NeedType.Shelter, 1)));
        Assert.True(atLimit.IsSuccess);
    }

    [Fact]
    public async Task Create_UncappedNeed_HasNoDailyLimit()
    {
        var world = new World();
        var result = await world.HandlerFor(Guid.NewGuid())
            .HandleAsync(Report(1, new NeedInput(NeedType.Presence, 5)));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task FamilyUpdate_OverLimit_Blocked_StandingUntouched()
    {
        var world = new World();
        var mother = Guid.NewGuid();
        var first = await world.HandlerFor(mother).HandleAsync(
            FamilyReport(FamilyLink.HouseholdMember, 4,
                [new NeedInput(NeedType.Food, 4)]));
        Assert.True(first.IsSuccess);

        // Four people: 12 rations at most. 13 blocks whole.
        var update = await world.HandlerFor(mother).HandleAsync(
            FamilyReport(FamilyLink.HouseholdMember, 4,
                [new NeedInput(NeedType.Food, 13)], lat: 39.50283));

        Assert.True(update.IsFailure);
        Assert.Equal("case.resource_daily_limit", update.Error.Code);
        var standing = Assert.Single(world.Cases.Store.Values);
        Assert.Equal(4, standing.Needs
            .Single(n => n.Type == NeedType.Food).Quantity);
        Assert.Empty(world.Audit.Store);
    }

    [Fact]
    public async Task ExternalSum_OverLimit_BlockedWithoutHouseholdFigures()
    {
        var world = new World();
        var mother = Guid.NewGuid();
        var neighbor = Guid.NewGuid();
        var first = await world.HandlerFor(mother).HandleAsync(
            FamilyReport(FamilyLink.HouseholdMember, 2,
                [new NeedInput(NeedType.Food, 5)]));
        Assert.True(first.IsSuccess);

        // The neighbour declares 9 people; the multiplier is
        // the household's own 2, so 7 rations pass its limit
        // of 6 and block — without revealing either figure.
        var second = await world.HandlerFor(neighbor).HandleAsync(
            FamilyReport(FamilyLink.Neighbor, 9,
                [new NeedInput(NeedType.Food, 7)], lat: 39.50283,
                householdSize: 2));

        Assert.True(second.IsFailure);
        Assert.Equal("case.resource_daily_limit", second.Error.Code);
        Assert.Contains("comida máximo 3 raciones por persona",
            second.Error.Message);
        Assert.DoesNotContain("máximo es", second.Error.Message);
        Assert.DoesNotContain("persona(s)", second.Error.Message);
        var standing = Assert.Single(world.Cases.Store.Values);
        Assert.Equal(5, standing.Needs
            .Single(n => n.Type == NeedType.Food).Quantity);
        Assert.Empty(standing.ExternalContributions);
        Assert.Empty(world.Audit.Store);
    }

    [Fact]
    public async Task Accept_OverLimit_Blocked_ProposalWithdrawnCapacityReleased()
    {
        var world = new World();
        var monitor = Guid.NewGuid();
        var created = await world.HandlerFor(monitor).HandleAsync(
            Report(1, new NeedInput(NeedType.Food, 3)));
        Assert.True(created.IsSuccess);
        var careCase = world.Cases.Store[created.Value.CaseId];
        // Three rations already at the scene: today's limit
        // for one person is already met before any delivery.
        Assert.True(careCase.AddResourceAtScene(
            monitor, NeedType.Food, 3).IsSuccess);

        var providerActor = Guid.NewGuid();
        var provider = Provider.Register(
            providerActor, ProviderKind.Person, "Vecina").Value;
        var node = provider.AddNode("Benimàmet",
            ServiceArea.Create(
                GeoPoint.Create(39.5028, -0.4186).Value, 10).Value,
            "Calle Ejemplo 1");
        var offer = provider.PublishCapacity(
            node.Id, ResourceType.Food, Capacity.Create(5).Value,
            new Schedule(TimeWindow.Create(
                Now.AddHours(-1), Now.AddHours(12)).Value),
            Now, Now.AddHours(12));
        var providers = new FakeProviderRepository();
        providers.Store[provider.Id] = provider;
        Assert.True(provider.ReserveCapacity(offer.Id, 1).IsSuccess);
        var proposal = Commitment.Propose(
            careCase.Id, provider.Id, offer.Id, 1, Now.AddMinutes(15));
        var commitments = new FakeCommitmentRepository();
        commitments.Store[proposal.Id] = proposal;

        var accept = new AcceptCommitmentHandler(
            world.Cases, commitments, providers, new FakeUnitOfWork(),
            world.Events, world.Clock,
            new FakeCurrentActor(providerActor, ActorRole.Provider,
                Scopes.CommitmentsRespond));
        var result = await accept.HandleAsync(
            new AcceptCommitmentCommand(proposal.Id));

        Assert.True(result.IsFailure);
        Assert.Equal("commitment.resource_daily_limit",
            result.Error.Code);
        Assert.Contains("comida máximo 3 raciones por persona",
            result.Error.Message);
        Assert.DoesNotContain("máximo es", result.Error.Message);
        // Blocked whole: never actionable again, capacity back.
        Assert.Equal(CommitmentStatus.Expired, proposal.Status);
        Assert.Equal(5,
            provider.CapacityOffers.First().Capacity.Available);
    }
}
