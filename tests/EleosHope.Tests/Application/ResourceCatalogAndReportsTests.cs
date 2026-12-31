using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.Features.Providers;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Console catalogue pages (Arlex, 2026-12-31 03:04/03:06): Recursos
/// paginated ecommerce-style with card image, Reportes emitted
/// ordered by distance, neither exposing precise address or exact
/// point; on accepting, the provider declares precise pickup and
/// vehicle and only then do monitor/provider see them.
/// </summary>
public class ResourceCatalogAndReportsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 3, 10, 0, TimeSpan.Zero);
    private readonly Guid _monitorId = Guid.NewGuid();
    private readonly FakeCareCaseRepository _cases = new();
    private readonly FakeProviderRepository _providers = new();
    private readonly FakeCommitmentRepository _commitments = new();
    private readonly FakeClock _clock = new(Now);

    private Provider SeedProvider(string name, double lat, double lon, string title)
    {
        var provider = Provider.Register(Guid.NewGuid(), ProviderKind.Person, name).Value;
        var node = provider.AddNode("nodo",
            ServiceArea.Create(GeoPoint.Create(lat, lon).Value, 20).Value,
            "Calle Precisa 99");
        provider.PublishCapacity(node.Id, ResourceType.Food,
            Capacity.Create(5).Value,
            new Schedule(TimeWindow.Create(Now.AddHours(-1), Now.AddHours(12)).Value),
            Now, Now.AddHours(12), title, "Descripción de la ficha", "foto-1.jpg");
        _providers.Store[provider.Id] = provider;
        return provider;
    }

    private ResourceCatalogHandler Catalog() => new(
        _providers, new FakeActorRepository(), _clock,
        new FakeCurrentActor(_monitorId, ActorRole.Monitor, Scopes.CasesReadOwn));

    private ReportsCatalogHandler Reports() => new(
        _cases, new FakeActorRepository(), _clock,
        new FakeCurrentActor(_monitorId, ActorRole.Monitor, Scopes.CasesReadOwn));

    [Fact]
    public async Task Catalog_PaginatedOrderedByDistance_CardWithoutPreciseAddress()
    {
        SeedProvider("Lejos", 39.60, -0.30, "Comida lejos");
        SeedProvider("Cerca", 39.503, -0.419, "Comida cerca");

        var page1 = await Catalog().HandleAsync(
            new ResourceCatalogQuery(1, 1, 39.5028, -0.4186));
        Assert.True(page1.IsSuccess);
        Assert.Equal(2, page1.Value.Total);
        Assert.Equal(2, page1.Value.TotalPages);
        Assert.True(page1.Value.OrderedByDistance);
        var first = Assert.Single(page1.Value.Items);
        Assert.Equal("Comida cerca", first.Title);
        Assert.Equal("foto-1.jpg", first.ImageKey);
        Assert.NotNull(first.DistanceKm);

        var page2 = await Catalog().HandleAsync(
            new ResourceCatalogQuery(2, 1, 39.5028, -0.4186));
        Assert.Equal("Comida lejos", Assert.Single(page2.Value.Items).Title);
    }

    [Fact]
    public async Task Reports_OrderedByDistance_NoExactPointNoReporter()
    {
        foreach (var (area, lat, lon) in new[]
                 { ("Lejos", 39.60, -0.30), ("Benimàmet", 39.5028, -0.4186) })
        {
            var careCase = CareCase.Report(
                Guid.NewGuid(), GeoPoint.Create(lat, lon).Value,
                PublicLocation.Create(area).Value, 1,
                Urgency.Of(UrgencyLevel.High), Consent.Granted(), Now).Value;
            careCase.AddNeed(NeedType.Food, 1);
            _cases.Store[careCase.Id] = careCase;
        }

        var result = await Reports().HandleAsync(
            new ReportsCatalogQuery(1, 12, 39.5028, -0.4186));
        Assert.True(result.IsSuccess);
        Assert.Equal("Benimàmet", result.Value.Items[0].PublicArea);
        Assert.True(result.Value.OrderedByDistance);
        // The item shape carries no coordinates or reporter at all.
        Assert.DoesNotContain(typeof(ReportCatalogItem).GetProperties(),
            p => p.Name.Contains("Lat") || p.Name.Contains("Lon")
                 || p.Name.Contains("Reporter"));
    }

    [Fact]
    public async Task Accept_WithPickupAndVehicle_ExposedOnlyAfterAcceptance()
    {
        var provider = SeedProvider("Hijo", 39.4550, -0.3880, "5 raciones");
        var offer = provider.CapacityOffers.Single();
        var careCase = CareCase.Report(
            _monitorId, GeoPoint.Create(39.5028, -0.4186).Value,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(UrgencyLevel.High), Consent.Granted(), Now).Value;
        careCase.AddNeed(NeedType.Food, 1);
        _cases.Store[careCase.Id] = careCase;
        var commitment = Commitment.Propose(
            careCase.Id, provider.Id, offer.Id, 1, Now.AddMinutes(15));
        _commitments.Store[commitment.Id] = commitment;

        ListMyIncidentsHandler Incidents() => new(
            _cases, _commitments, _providers, _clock,
            new FakeCurrentActor(_monitorId, ActorRole.Monitor, Scopes.CasesReadOwn));

        var before = await Incidents().HandleAsync(new ListMyIncidentsQuery());
        var resourceBefore = before.Value.Active.Single().Resources.Single();
        Assert.Null(resourceBefore.OriginAddress);
        Assert.Null(resourceBefore.Vehicle);

        var accept = new AcceptCommitmentHandler(
            _cases, _commitments, _providers, new FakeUnitOfWork(),
            new FakeEventPublisher(), _clock,
            new FakeCurrentActor(provider.ActorId, ActorRole.Provider,
                Scopes.CommitmentsRespond));
        var accepted = await accept.HandleAsync(new AcceptCommitmentCommand(
            commitment.Id, "Calle de Salida 7, San Marcelino",
            39.4550, -0.3880, TransportMode.Motorcycle));
        Assert.True(accepted.IsSuccess);

        var after = await Incidents().HandleAsync(new ListMyIncidentsQuery());
        var resourceAfter = after.Value.AwaitingConfirmation
            .Single().Resources.Single();
        Assert.Equal("Calle de Salida 7, San Marcelino", resourceAfter.OriginAddress);
        Assert.Equal(TransportMode.Motorcycle, resourceAfter.Vehicle);
    }
}
