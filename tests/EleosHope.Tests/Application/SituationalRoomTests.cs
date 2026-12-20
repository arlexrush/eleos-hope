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
/// Situational room: open aggregate by zone/city, counts only, case
/// numbers suppressed in zones with fewer than 3 active cases, and no
/// exact position, name or id anywhere in the output.
/// </summary>
public sealed class SituationalRoomTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static CareCase Case(string zone, UrgencyLevel urgency, NeedType need, int quantity)
    {
        var careCase = CareCase.Report(
            Guid.NewGuid(), GeoPoint.Create(39.4710, -0.3910).Value,
            PublicLocation.Create(zone).Value, 1,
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
        provider.PublishCapacity(null, resource, Capacity.Create(units).Value,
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

        // Campanar has a lone case: its case numbers are suppressed.
        var campanar = room.Zones.Single(z => z.Zone == "Campanar");
        Assert.True(campanar.CasesSuppressed);
        Assert.Null(campanar.ActiveCases);
        Assert.Empty(campanar.CasesByUrgency);
        Assert.Empty(campanar.Needs);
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
    public void Aggregate_OutputCarriesNoExactPositionNameOrId()
    {
        var cases = new[]
        {
            Case("Benimàmet", UrgencyLevel.High, NeedType.Food, 1),
            Case("Benimàmet", UrgencyLevel.High, NeedType.Food, 1),
            Case("Benimàmet", UrgencyLevel.High, NeedType.Food, 1)
        };
        var (provider, providerActor) = ProviderWithOffer("Benimàmet", ResourceType.Food, 5);
        providerActor.ShareDutyLocation(
            GeoPoint.Create(39.4710, -0.3910).Value, Now, TimeSpan.FromHours(2));

        var room = SituationalRoomAggregator.Aggregate(
            SituationScale.Neighborhood, Now, cases, [provider],
            new Dictionary<Guid, string?> { [provider.Id] = providerActor.Zone },
            [], [providerActor]);

        var json = JsonSerializer.Serialize(room);
        Assert.DoesNotContain("39.471", json);
        Assert.DoesNotContain("-0.391", json);
        Assert.DoesNotContain("Vecina Proveedora", json);
        Assert.DoesNotContain(cases[0].Id.ToString(), json);
        Assert.DoesNotContain(providerActor.Id.ToString(), json);
    }

    [Fact]
    public async Task Handler_RequiresAggregateScope()
    {
        var handler = new SituationalRoomHandler(
            new FakeCareCaseRepository(), new FakeProviderRepository(),
            new FakeCommitmentRepository(), new FakeActorRepository(),
            new FakeClock(Now),
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.Volunteer));

        var result = await handler.HandleAsync(new SituationalRoomQuery());

        Assert.True(result.IsFailure);
        Assert.Equal("auth.forbidden", result.Error.Code);
    }

    [Fact]
    public async Task Handler_WithScope_ReturnsAggregate()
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
                Guid.NewGuid(), ActorRole.Volunteer, Scopes.SituationReadAggregate));

        var result = await handler.HandleAsync(
            new SituationalRoomQuery(SituationScale.Neighborhood));

        Assert.True(result.IsSuccess);
        Assert.Equal(3, Assert.Single(result.Value.Zones).ActiveCases);
    }
}
