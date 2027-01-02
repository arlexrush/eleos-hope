using System.Text.Json;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Situation;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Situational room: Administrator-only whole-system dashboard
/// (Arlex, corrected 2026-12-20) — aggregates by zone/city with no
/// suppression, map pins of incidents and located offers, live /
/// history / mobilisation / impact indicators, persisted per-admin
/// configuration, and rejection for anonymous/volunteer callers.
/// </summary>
public sealed class SituationalRoomTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static CareCase Case(string zone, UrgencyLevel urgency, NeedType need, int quantity)
    {
        var careCase = CareCase.Report(
            Guid.NewGuid(), GeoPoint.Create(39.4710, -0.3910).Value,
            PublicLocation.Create(zone).Value, quantity,
            Urgency.Of(urgency), Consent.Unknown(), Now).Value;
        careCase.AddNeed(need, quantity);
        return careCase;
    }

    private static (Provider Provider, Actor Actor) ProviderWithOffer(
        string zone, ResourceType resource, int units)
    {
        var actor = Actor.RegisterVolunteer(
            Guid.NewGuid().ToString(), "Vecina Proveedora", null, zone, Now).Value;
        var provider = Provider.Register(actor.Id, ProviderKind.Person, "Vecina Proveedora").Value;
        var node = provider.AddNode("Base " + zone,
            ServiceArea.Create(GeoPoint.Create(39.4720, -0.3920).Value, 5).Value,
            "Calle del Cuidado 1");
        provider.PublishCapacity(node.Id, resource, Capacity.Create(units).Value,
            new Schedule(TimeWindow.Create(Now.AddHours(-1), Now.AddDays(1)).Value),
            Now, Now.AddDays(2));
        return (provider, actor);
    }

    [Fact]
    public void Aggregate_ByZone_CountsCasesNeedsResourcesAndOnTheWay()
    {
        var cases = new[]
        {
            Case("Benimàmet", UrgencyLevel.High, NeedType.Food, 2),
            Case("Benimàmet", UrgencyLevel.High, NeedType.Food, 1),
            Case("Benimàmet", UrgencyLevel.Low, NeedType.Blanket, 3),
            Case("Campanar", UrgencyLevel.Critical, NeedType.Bed, 1)
        };
        var (provider, providerActor) = ProviderWithOffer("Benimàmet", ResourceType.Food, 5);
        var commitment = Commitment.Propose(
            cases[0].Id, provider.Id, provider.CapacityOffers.First().Id, 2, Now.AddHours(4));
        Assert.True(commitment.Accept(Now).IsSuccess);
        var volunteer = Actor.RegisterVolunteer("v1", "Voluntario", null, "Benimàmet", Now).Value;
        volunteer.ShareDutyLocation(GeoPoint.Create(39.47, -0.39).Value, Now, TimeSpan.FromHours(2));

        var room = SituationalRoomAggregator.Aggregate(
            SituationScale.Neighborhood, Now, cases, [provider],
            new Dictionary<Guid, string?> { [provider.Id] = providerActor.Zone },
            [commitment], [volunteer]);

        var benimamet = room.Zones.Single(z => z.Zone == "Benimàmet");
        Assert.Equal(3, benimamet.ActiveCases);
        Assert.False(benimamet.CasesSuppressed);
        Assert.Equal(2, benimamet.CasesByUrgency.Single(c => c.Kind == "High").Count);
        Assert.Equal(3, benimamet.Needs.Single(c => c.Kind == "Food").Count);
        Assert.Equal(5, benimamet.ResourcesAvailable.Single(c => c.Kind == "Food").Count);
        Assert.Equal(1, benimamet.CommitmentsOnTheWay);
        Assert.Equal(1, benimamet.VolunteersOnDuty);

        // No suppression for the Administrator: even a lone case shows.
        var campanar = room.Zones.Single(z => z.Zone == "Campanar");
        Assert.False(campanar.CasesSuppressed);
        Assert.Equal(1, campanar.ActiveCases);
        Assert.Equal(1, campanar.CasesByUrgency.Single(c => c.Kind == "Critical").Count);

        // Pins: every incident exact + the located offer.
        Assert.Equal(4, room.Pins.Count(p => p.Kind == "case"));
        var offerPin = Assert.Single(room.Pins, p => p.Kind == "offer");
        Assert.Equal(39.4720, offerPin.Latitude);
        Assert.Equal("Food", offerPin.Resource);
        Assert.Equal(5, offerPin.Quantity);
    }

    [Fact]
    public void Aggregate_CityScale_OneBucketShownWhole()
    {
        var cases = new[]
        {
            Case("Benimàmet", UrgencyLevel.High, NeedType.Food, 1),
            Case("Campanar", UrgencyLevel.Low, NeedType.Water, 1)
        };

        var room = SituationalRoomAggregator.Aggregate(
            SituationScale.City, Now, cases, [], new Dictionary<Guid, string?>(), [], []);

        var city = Assert.Single(room.Zones);
        Assert.Equal("Valencia", city.Zone);
        Assert.Equal(2, city.ActiveCases);
        Assert.False(city.CasesSuppressed);
    }

    [Fact]
    public void Aggregate_AdminPinsCarryExactCaseAndOfferPositions()
    {
        var cases = new[] { Case("Benimàmet", UrgencyLevel.High, NeedType.Food, 1) };
        var (provider, providerActor) = ProviderWithOffer("Benimàmet", ResourceType.Food, 5);

        var room = SituationalRoomAggregator.Aggregate(
            SituationScale.Neighborhood, Now, cases, [provider],
            new Dictionary<Guid, string?> { [provider.Id] = providerActor.Zone },
            [], [providerActor]);

        var casePin = Assert.Single(room.Pins, p => p.Kind == "case");
        Assert.Equal(cases[0].Id, casePin.Id);
        Assert.Equal(39.4710, casePin.Latitude);
        Assert.Equal("High", casePin.Urgency);
        var offerPin = Assert.Single(room.Pins, p => p.Kind == "offer");
        Assert.Equal("Vecina Proveedora", offerPin.Provider);
        Assert.Equal("Calle del Cuidado 1", offerPin.Address);
    }

    [Theory]
    [InlineData(ActorRole.Volunteer, new[] { Scopes.SituationReadAggregate })]
    [InlineData(ActorRole.Volunteer, new[] { Scopes.CoordinationManage })]
    [InlineData(ActorRole.EleosCoordinador, new[] { Scopes.CoordinationManage })]
    [InlineData(ActorRole.Administrator, new string[0])]
    public async Task Handler_RejectsNonAdministrator(ActorRole role, string[] scopes)
    {
        var handler = new SituationalRoomHandler(
            new FakeCareCaseRepository(), new FakeProviderRepository(),
            new FakeCommitmentRepository(), new FakeActorRepository(),
            new FakeClock(Now),
            new FakeCurrentActor(Guid.NewGuid(), role, scopes));

        var result = await handler.HandleAsync(new SituationalRoomQuery());

        Assert.True(result.IsFailure);
        Assert.Equal("auth.forbidden", result.Error.Code);
    }

    [Fact]
    public async Task Handler_Administrator_ReturnsDashboardAndPins()
    {
        var cases = new FakeCareCaseRepository();
        foreach (var careCase in new[]
                 {
                     Case("Benimàmet", UrgencyLevel.High, NeedType.Food, 1),
                     Case("Benimàmet", UrgencyLevel.Low, NeedType.Water, 1),
                     Case("Benimàmet", UrgencyLevel.Low, NeedType.Water, 1)
                 })
            cases.Store[careCase.Id] = careCase;
        var handler = new SituationalRoomHandler(
            cases, new FakeProviderRepository(), new FakeCommitmentRepository(),
            new FakeActorRepository(), new FakeClock(Now),
            new FakeCurrentActor(
                Guid.NewGuid(), ActorRole.Administrator, Scopes.CoordinationManage));

        var result = await handler.HandleAsync(
            new SituationalRoomQuery(SituationScale.Neighborhood));

        Assert.True(result.IsSuccess);
        Assert.Equal(3, Assert.Single(result.Value.Zones).ActiveCases);
        Assert.Equal(3, result.Value.Dashboard.Live.ActiveCases);
        Assert.Equal(3, result.Value.Pins.Count(p => p.Kind == "case"));
    }

    [Fact]
    public async Task Dashboard_IndicatorsFromRealDataOnly()
    {
        var cases = new FakeCareCaseRepository();
        var open = Case("Benimàmet", UrgencyLevel.High, NeedType.Food, 2);
        var closed = Case("Benimàmet", UrgencyLevel.Low, NeedType.Water, 1);
        Assert.True(closed.Close("Atendida", null).IsSuccess);
        cases.Store[open.Id] = open;
        cases.Store[closed.Id] = closed;
        var (provider, providerActor) = ProviderWithOffer("Benimàmet", ResourceType.Food, 5);
        var providers = new FakeProviderRepository();
        providers.Store[provider.Id] = provider;
        var actors = new FakeActorRepository();
        actors.Store[providerActor.Id] = providerActor;
        var commitments = new FakeCommitmentRepository();
        var accepted = Commitment.Propose(
            open.Id, provider.Id, provider.CapacityOffers.First().Id, 2, Now.AddHours(4));
        Assert.True(accepted.Accept(Now).IsSuccess);
        commitments.Store[accepted.Id] = accepted;
        var handler = new SituationalRoomHandler(
            cases, providers, commitments, actors, new FakeClock(Now),
            new FakeCurrentActor(
                Guid.NewGuid(), ActorRole.Administrator, Scopes.CoordinationManage));

        var result = await handler.HandleAsync(
            new SituationalRoomQuery(PeriodDays: 30));

        Assert.True(result.IsSuccess);
        var d = result.Value.Dashboard;
        Assert.Equal(1, d.Live.ActiveCases);
        Assert.Equal(2, d.History.ReportedInPeriod);
        Assert.Equal(1, d.History.ClosedTotal);
        Assert.Contains("no disponibles", d.History.ResponseTimesNote);
        Assert.Equal(1, d.Mobilization.AcceptedOrCompleted);
        Assert.Equal(2, d.Mobilization.ResourcesMobilizedByType
            .Single(c => c.Kind == "Food").Count);
        var impact = Assert.Single(d.ImpactByZone);
        Assert.Equal(2, impact.CasesTotal);
        Assert.Equal(0.5, impact.ResolvedShare);
    }

    [Fact]
    public async Task DashboardConfig_PersistsPerAdministrator_RejectsVolunteer()
    {
        var admin = Actor.Register("admin-1", "Arlex", ActorRole.Administrator).Value;
        var actors = new FakeActorRepository();
        actors.Store[admin.Id] = admin;
        var handler = new SituationalDashboardConfigHandler(
            actors, new FakeUnitOfWork(),
            new FakeCurrentActor(admin.Id, ActorRole.Administrator, Scopes.CoordinationManage));

        var configured = await handler.ConfigureAsync(new SituationalDashboardConfig(
            ["live", "map", "bogus"], "ciudad", "Benimàmet", 7, "Food", "High"));

        Assert.True(configured.IsSuccess);
        Assert.Equal(["live", "map"], configured.Value.Cards);
        var read = await handler.GetAsync();
        Assert.True(read.IsSuccess);
        Assert.Equal("ciudad", read.Value.Scale);
        Assert.Equal(7, read.Value.PeriodDays);

        var volunteer = new SituationalDashboardConfigHandler(
            actors, new FakeUnitOfWork(),
            new FakeCurrentActor(
                Guid.NewGuid(), ActorRole.Volunteer, Scopes.CoordinationManage));
        Assert.True((await volunteer.GetAsync()).IsFailure);
        Assert.True((await volunteer.ConfigureAsync(
            SituationalDashboardConfig.Default)).IsFailure);
    }
}
