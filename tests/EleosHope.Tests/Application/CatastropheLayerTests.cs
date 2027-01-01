using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Catastrophe;
using EleosHope.Application.Features.Coordination;
using EleosHope.Domain.Alerts.Enums;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.Ontology;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Microsoft.Extensions.Options;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Slice 5 of the ontology (Arlex, 2027-01-01): catastrophe layer
/// complete in model and register — alert/prevention, impact in
/// course, post-impact basic needs, reunification by referral only,
/// reconstruction, wars and conflicts without positions of armed
/// actors — coordination by layers with verified institutional
/// actors by territory, and input ports for seismological and
/// climatological prediction alerts as data with source and
/// territory, never invented.
/// Case point: Benimàmet, Valencia (39.5028,-0.4186).
/// </summary>
public class CatastropheLayerTests
{
    private static readonly DateTimeOffset Now =
        new(2027, 1, 1, 3, 0, 0, TimeSpan.Zero);
    private readonly Guid _monitorId = Guid.NewGuid();
    private readonly FakeCareCaseRepository _cases = new();
    private readonly FakeProviderRepository _providers = new();
    private readonly FakeActorRepository _actors = new();
    private readonly FakeCommitmentRepository _commitments = new();
    private readonly FakeExternalPredictionAlertRepository _alerts = new();
    private readonly FakeEventPublisher _events = new();
    private readonly FakeClock _clock = new(Now);

    private CoordinateCaseHandler Coordinator() => new(
        _cases, _providers, _actors, _commitments,
        new FakeUnitOfWork(), _events, _clock,
        new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
            Scopes.CoordinationManage),
        Options.Create(new CoverageOptions()));

    private static Territory Valencia() => Territory.Create(
        "España", "Comunitat Valenciana", "Valencia", "46035").Value;

    private Guid SeedCase(
        IncidentEventType type, NeedType need,
        IncidentVariableInput[]? variables = null,
        UrgencyLevel urgency = UrgencyLevel.Critical)
    {
        var careCase = CareCase.Report(
            _monitorId, GeoPoint.Create(39.5028, -0.4186).Value,
            PublicLocation.Create("Benimàmet").Value, 100,
            Urgency.Of(urgency), Consent.Unknown(), Now,
            type, language: "es", variables: variables,
            territory: Valencia()).Value;
        careCase.AddNeed(need, 1);
        _cases.Store[careCase.Id] = careCase;
        return careCase.Id;
    }

    private Provider SeedProvider(
        string name, ResourceType resource, double lat = 39.5030,
        ProviderKind kind = ProviderKind.Church, Guid? actorId = null)
    {
        var provider = Provider.Register(
            actorId ?? Guid.NewGuid(), kind, name).Value;
        var node = provider.AddNode(name,
            ServiceArea.Create(GeoPoint.Create(lat, -0.4186).Value, 50).Value);
        provider.PublishCapacity(
            node.Id, resource, Capacity.Create(5).Value,
            new Schedule(TimeWindow.Create(
                Now.AddHours(-1), Now.AddHours(12)).Value),
            Now, Now.AddHours(12));
        _providers.Store[provider.Id] = provider;
        return provider;
    }

    private Provider SeedInstitution(
        string name, OfficialServiceKind kind, ResourceType resource,
        Territory? territory = null, bool verified = true,
        IncidentLayer[]? layers = null, double lat = 39.5100,
        Guid? actorId = null)
    {
        var provider = SeedProvider(
            name, resource, lat, ProviderKind.PublicService, actorId);
        var declared = provider.DeclareInstitutionalProfile(
            kind, territory ?? Valencia(),
            layers ?? [IncidentLayer.Catastrophe]);
        Assert.True(declared.IsSuccess);
        if (verified)
            Assert.True(provider.DecideInstitutionalProfile(
                Guid.NewGuid(), Now, approve: true).IsSuccess);
        return provider;
    }

    private static ExternalAlertInput DanaAlert(
        string reference = "AEMET-2027-001") => new(
        ExternalAlertSourceKind.Climatological,
        "AEMET", reference, "DANA / lluvias torrenciales",
        "Aviso rojo por lluvias torrenciales en Valencia",
        "Evite desplazamientos innecesarios.",
        ExternalAlertSeverity.Critical,
        "España", "Comunitat Valenciana", "Valencia", null,
        Now.AddHours(-1), Now.AddHours(-1), Now.AddHours(12));

    [Fact]
    public async Task ImpactOngoing_NearbyChurchNotNotified_VerifiedFireOfTerritoryIs()
    {
        var caseId = SeedCase(
            IncidentEventType.DisasterImpactOngoing, NeedType.Shelter,
            [new IncidentVariableInput("phenomenon", "Inundación")]);
        SeedProvider("Iglesia cercana", ResourceType.ShelterPlace, lat: 39.5029);
        var fire = SeedInstitution(
            "Bomberos Valencia", OfficialServiceKind.FireAndRescue,
            ResourceType.ShelterPlace);

        var result = await Coordinator().HandleAsync(
            new CoordinateCaseCommand(caseId));

        Assert.True(result.IsSuccess);
        var proposed = Assert.Single(result.Value.ProposedCommitmentIds);
        Assert.Equal(fire.Id, _commitments.Store[proposed].ProviderId);
        Assert.Single(_commitments.Store.Values);
    }

    [Fact]
    public async Task ImpactOngoing_PendingOrOtherTerritoryInstitution_NotNotified()
    {
        var caseId = SeedCase(
            IncidentEventType.DisasterImpactOngoing, NeedType.Shelter,
            [new IncidentVariableInput("phenomenon", "Terremoto")]);
        SeedInstitution(
            "Protección civil declarada",
            OfficialServiceKind.CivilProtection, ResourceType.ShelterPlace,
            verified: false);
        SeedInstitution(
            "Bomberos Madrid", OfficialServiceKind.FireAndRescue,
            ResourceType.ShelterPlace,
            Territory.Create("España", "Madrid", "Madrid", "28001").Value);

        var result = await Coordinator().HandleAsync(
            new CoordinateCaseCommand(caseId));

        Assert.Empty(result.Value.ProposedCommitmentIds);
        Assert.Equal("no_providers", result.Value.Coverage.State);
        Assert.Contains("no de la capa o el territorio",
            result.Value.Coverage.Message);
    }

    [Fact]
    public void ServiceKindBoundsCatastropheTypes()
    {
        var social = SeedInstitution(
            "Servicios sociales", OfficialServiceKind.SocialServices,
            ResourceType.Presence);
        var fire = SeedInstitution(
            "Bomberos", OfficialServiceKind.FireAndRescue,
            ResourceType.Presence);
        var unspecified = SeedInstitution(
            "Servicio sin especificar", OfficialServiceKind.OtherOfficial,
            ResourceType.Presence);
        var catastrophe = new[]
            { IncidentLayer.Catastrophe, IncidentLayer.Emergency };

        // Prevention and impact are not social-services work;
        // post-impact and reunification are.
        Assert.False(social.CanAttend(
            IncidentEventType.DisasterAlertPrevention,
            catastrophe, Valencia()));
        Assert.False(social.CanAttend(
            IncidentEventType.DisasterImpactOngoing,
            catastrophe, Valencia()));
        Assert.True(social.CanAttend(
            IncidentEventType.PostDisasterReunification,
            catastrophe, Valencia()));
        Assert.True(fire.CanAttend(
            IncidentEventType.DisasterImpactOngoing,
            catastrophe, Valencia()));
        Assert.False(fire.CanAttend(
            IncidentEventType.PostDisasterReunification,
            catastrophe, Valencia()));
        Assert.False(unspecified.CanAttend(
            IncidentEventType.DisasterImpactOngoing,
            catastrophe, Valencia()));
    }

    [Fact]
    public void CatastropheOnlyInstitution_CanDeclare_CommunityOnlyCannot()
    {
        var provider = Provider.Register(
            Guid.NewGuid(), ProviderKind.PublicService,
            "Protección civil").Value;
        Assert.True(provider.DeclareInstitutionalProfile(
            OfficialServiceKind.CivilProtection, Valencia(),
            [IncidentLayer.Catastrophe]).IsSuccess);
        Assert.True(provider.DeclareInstitutionalProfile(
            OfficialServiceKind.CivilProtection, Valencia(),
            [IncidentLayer.Individual, IncidentLayer.Family]).IsFailure);
    }

    [Fact]
    public async Task PostDisasterBasicNeeds_CommunityChurchAttendsAtScale()
    {
        var caseId = SeedCase(
            IncidentEventType.PostDisasterBasicNeeds, NeedType.Water,
            urgency: UrgencyLevel.High);
        var church = SeedProvider("Iglesia", ResourceType.Water);

        var result = await Coordinator().HandleAsync(
            new CoordinateCaseCommand(caseId));

        var proposed = Assert.Single(result.Value.ProposedCommitmentIds);
        Assert.Equal(church.Id, _commitments.Store[proposed].ProviderId);
    }

    [Fact]
    public void AlertPrevention_RequiresPhenomenonAndOfficialSource()
    {
        var withoutSource = CareCase.Report(
            _monitorId, GeoPoint.Create(39.5028, -0.4186).Value,
            PublicLocation.Create("Benimàmet").Value, 100,
            Urgency.Of(UrgencyLevel.High), Consent.Unknown(), Now,
            IncidentEventType.DisasterAlertPrevention,
            variables:
            [new IncidentVariableInput("phenomenon", "DANA")],
            territory: Valencia());
        Assert.True(withoutSource.IsFailure);
        Assert.Equal("case.variable_required", withoutSource.Error.Code);

        var withSource = CareCase.Report(
            _monitorId, GeoPoint.Create(39.5028, -0.4186).Value,
            PublicLocation.Create("Benimàmet").Value, 100,
            Urgency.Of(UrgencyLevel.High), Consent.Unknown(), Now,
            IncidentEventType.DisasterAlertPrevention,
            variables:
            [
                new IncidentVariableInput("phenomenon", "DANA"),
                new IncidentVariableInput("officialSource", "AEMET"),
                new IncidentVariableInput(
                    "externalAlertReference", "AEMET-2027-001"),
            ],
            territory: Valencia());
        Assert.True(withSource.IsSuccess);
        Assert.False(withSource.Value.RequiresImmediateOfficialReferral());
    }

    [Fact]
    public void ArmedConflict_NoVariableCapturesArmedPositions()
    {
        var definition = IncidentCatalog.Of(
            IncidentEventType.ArmedConflictCollectiveViolence);
        Assert.DoesNotContain(definition.Variables,
            v => v.Key.Contains("position", StringComparison.OrdinalIgnoreCase)
                || v.Key.Contains("armed", StringComparison.OrdinalIgnoreCase));

        var withPositions = CareCase.Report(
            _monitorId, GeoPoint.Create(39.5028, -0.4186).Value,
            PublicLocation.Create("Benimàmet").Value, 100,
            Urgency.Of(UrgencyLevel.Critical), Consent.Unknown(), Now,
            IncidentEventType.ArmedConflictCollectiveViolence,
            variables:
            [new IncidentVariableInput("armedPositions", "…")],
            territory: Valencia());
        Assert.True(withPositions.IsFailure);
        Assert.Equal("case.variable_unknown", withPositions.Error.Code);
    }

    [Fact]
    public async Task CreateCase_CriticalImpact_ReferralFirst()
    {
        var handler = new CreateCaseHandler(
            _cases, new FakeUnitOfWork(), _events, _clock,
            new FakeCurrentActor(_monitorId, ActorRole.Monitor,
                Scopes.CasesReport));
        var result = await handler.HandleAsync(new CreateCaseCommand(
            39.5028, -0.4186, "Benimàmet", 100, UrgencyLevel.Critical,
            ConsentStatus.Unknown,
            [new NeedInput(NeedType.Shelter, 10)], [],
            Layer: IncidentLayer.Catastrophe,
            EventType: IncidentEventType.DisasterImpactOngoing,
            Variables:
            [new IncidentVariableInput("phenomenon", "Inundación")],
            TerritoryCountry: "España", TerritoryLocality: "Valencia"));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.OfficialReferralRequired);
        Assert.Equal(
            result.Value.OfficialReferralGuidance,
            result.Value.Logistics.NextSteps[0]);
    }

    [Fact]
    public async Task CreateCase_Reunification_ReferralOnlyGuidance()
    {
        var handler = new CreateCaseHandler(
            _cases, new FakeUnitOfWork(), _events, _clock,
            new FakeCurrentActor(_monitorId, ActorRole.Monitor,
                Scopes.CasesReport));
        var result = await handler.HandleAsync(new CreateCaseCommand(
            39.5028, -0.4186, "Benimàmet", 1, UrgencyLevel.High,
            ConsentStatus.Granted,
            [new NeedInput(NeedType.Accompaniment, 1)], [],
            Layer: IncidentLayer.Catastrophe,
            EventType: IncidentEventType.PostDisasterReunification,
            TerritoryCountry: "España", TerritoryLocality: "Valencia"));

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.OfficialReferralRequired);
        Assert.Contains(result.Value.Logistics.NextSteps,
            step => step.Contains("never publishes lists of people"));
    }

    [Fact]
    public async Task RegisterExternalAlert_Coordinator_DedupesBySourceReference()
    {
        var handler = new RegisterExternalAlertHandler(
            _alerts, _providers, new FakeUnitOfWork(), _clock,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
                Scopes.CoordinationManage));

        var first = await handler.HandleAsync(
            new RegisterExternalAlertCommand(DanaAlert()));
        var again = await handler.HandleAsync(
            new RegisterExternalAlertCommand(DanaAlert()));

        Assert.True(first.IsSuccess);
        Assert.False(first.Value.Duplicate);
        Assert.True(first.Value.Active);
        Assert.True(again.IsSuccess);
        Assert.True(again.Value.Duplicate);
        Assert.Equal(first.Value.AlertId, again.Value.AlertId);
        Assert.Single(_alerts.Store);
    }

    [Fact]
    public async Task RegisterExternalAlert_VolunteerRefused_VerifiedInstitutionOfTerritoryAllowed()
    {
        // The institution's competence (Valencia()) names postal
        // code 46035, so the alert must name it too: strict cover
        // never treats a missing level as proof (PR #70).
        var alert = DanaAlert() with { TerritoryPostalCode = "46035" };
        var volunteer = new RegisterExternalAlertHandler(
            _alerts, _providers, new FakeUnitOfWork(), _clock,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.Volunteer,
                Scopes.CapacityPublish));
        var refused = await volunteer.HandleAsync(
            new RegisterExternalAlertCommand(alert));
        Assert.True(refused.IsFailure);
        Assert.Empty(_alerts.Store);

        var actorId = Guid.NewGuid();
        SeedInstitution(
            "Protección civil Valencia",
            OfficialServiceKind.CivilProtection, ResourceType.Presence,
            actorId: actorId);
        var institution = new RegisterExternalAlertHandler(
            _alerts, _providers, new FakeUnitOfWork(), _clock,
            new FakeCurrentActor(actorId, ActorRole.Volunteer,
                Scopes.CapacityPublish));
        var allowed = await institution.HandleAsync(
            new RegisterExternalAlertCommand(alert));
        Assert.True(allowed.IsSuccess);
        Assert.Single(_alerts.Store);
    }

    [Fact]
    public async Task RegisterExternalAlert_WithoutSourceOrTerritory_Rejected()
    {
        var handler = new RegisterExternalAlertHandler(
            _alerts, _providers, new FakeUnitOfWork(), _clock,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
                Scopes.CoordinationManage));

        var noSource = await handler.HandleAsync(
            new RegisterExternalAlertCommand(
                DanaAlert() with { SourceName = " " }));
        Assert.True(noSource.IsFailure);

        var noTerritory = await handler.HandleAsync(
            new RegisterExternalAlertCommand(DanaAlert("X-2") with
            {
                TerritoryRegion = null,
                TerritoryLocality = null,
                TerritoryPostalCode = null
            }));
        Assert.True(noTerritory.IsFailure);
        Assert.Empty(_alerts.Store);
    }

    [Fact]
    public async Task ListExternalAlerts_ByTerritory_ActiveOnly()
    {
        var register = new RegisterExternalAlertHandler(
            _alerts, _providers, new FakeUnitOfWork(), _clock,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
                Scopes.CoordinationManage));
        await register.HandleAsync(
            new RegisterExternalAlertCommand(DanaAlert()));
        await register.HandleAsync(new RegisterExternalAlertCommand(
            DanaAlert("AEMET-2027-002") with
            {
                TerritoryRegion = "Madrid",
                TerritoryLocality = "Madrid",
                ValidFrom = Now.AddDays(-2),
                ValidUntil = Now.AddDays(-1)
            }));

        var list = new ListExternalAlertsHandler(
            _alerts, _clock,
            new FakeCurrentActor(_monitorId, ActorRole.Monitor,
                Scopes.CasesReport));
        var valencia = await list.HandleAsync(new ListExternalAlertsQuery(
            "España", null, "Benimàmet", "46035"));
        // The Valencia alert does not cover locality Benimàmet by
        // name: a conflicting locality still excludes it.
        Assert.Empty(valencia.Value);
        // Listing is a partial search (Copilot review, PR #73):
        // a region-only query finds the alert even though the
        // alert also names its locality, and the expired Madrid
        // alert never answers an active-only query.
        var byRegion = await list.HandleAsync(
            new ListExternalAlertsQuery(
                TerritoryRegion: "Comunitat Valenciana"));
        var regionAlert = Assert.Single(byRegion.Value);
        Assert.Equal("AEMET", regionAlert.SourceName);
        var byTerritory = await list.HandleAsync(
            new ListExternalAlertsQuery(
                "España", "Comunitat Valenciana", "Valencia"));
        var alert = Assert.Single(byTerritory.Value);
        Assert.Equal("AEMET", alert.SourceName);

        var all = await list.HandleAsync(
            new ListExternalAlertsQuery(ActiveOnly: false));
        Assert.Equal(2, all.Value.Count);
    }

    private sealed class FakePredictionSource(
        string name, IReadOnlyList<ExternalAlertInput> alerts)
        : IPredictionAlertSource
    {
        public string SourceName { get; } = name;
        public Task<IReadOnlyList<ExternalAlertInput>>
            FetchCurrentAlertsAsync(
                CancellationToken cancellationToken = default) =>
            Task.FromResult(alerts);
    }

    [Fact]
    public async Task ImportExternalAlerts_NoSourceConnected_ImportsNothingHonestly()
    {
        var handler = new ImportExternalAlertsHandler(
            [], _alerts, new FakeUnitOfWork(), _clock,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
                Scopes.CoordinationManage));

        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.ConnectedSources);
        Assert.Equal(0, result.Value.Registered);
        Assert.Empty(_alerts.Store);
    }

    [Fact]
    public async Task ImportExternalAlerts_RegistersDedupesAndRejects()
    {
        var source = new FakePredictionSource("IGN sismología",
        [
            DanaAlert() with
            {
                SourceKind = ExternalAlertSourceKind.Seismological,
                SourceName = "IGN",
                ExternalReference = "IGN-2027-7",
                Phenomenon = "Terremoto",
                Headline = "Terremoto M4.1 en Valencia"
            },
            DanaAlert() with
            {
                SourceKind = ExternalAlertSourceKind.Seismological,
                SourceName = "IGN",
                ExternalReference = "IGN-2027-7",
                Phenomenon = "Terremoto",
                Headline = "Terremoto M4.1 en Valencia"
            },
            DanaAlert("BAD-1") with { SourceName = "" },
        ]);
        var handler = new ImportExternalAlertsHandler(
            [source], _alerts, new FakeUnitOfWork(), _clock,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
                Scopes.CoordinationManage));

        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(["IGN sismología"], result.Value.ConnectedSources);
        Assert.Equal(1, result.Value.Registered);
        Assert.Equal(1, result.Value.Duplicates);
        Assert.Equal(1, result.Value.Rejected);
        Assert.Single(_alerts.Store);
    }

    [Fact]
    public async Task Import_RejectedEntry_DoesNotSuppressValidSameKey()
    {
        // Copilot review, PR #73: the batch key was marked seen
        // before validation, so a blank-headline entry rejected
        // first suppressed the valid entry with the same
        // source/reference and neither was persisted.
        var source = new FakePredictionSource("AEMET",
        [
            DanaAlert() with { Headline = " " },
            DanaAlert(),
            DanaAlert(),
        ]);
        var handler = new ImportExternalAlertsHandler(
            [source], _alerts, new FakeUnitOfWork(), _clock,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
                Scopes.CoordinationManage));

        var result = await handler.HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.Registered);
        Assert.Equal(1, result.Value.Duplicates);
        Assert.Equal(1, result.Value.Rejected);
        var stored = Assert.Single(_alerts.Store);
        Assert.Equal(
            "Aviso rojo por lluvias torrenciales en Valencia",
            stored.Headline);
    }

    private sealed class BlockingUnitOfWork : IUnitOfWork
    {
        public TaskCompletionSource SaveStarted { get; } = new();
        public TaskCompletionSource ReleaseSave { get; } = new();
        public async Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            SaveStarted.TrySetResult();
            await ReleaseSave.Task;
        }
        public Task<T> ExecuteInTransactionAsync<T>(
            Func<Task<T>> work,
            CancellationToken cancellationToken = default) => work();
    }

    [Fact]
    public async Task Import_GateHeldThroughSave_ConcurrentRegisterDedupes()
    {
        // Copilot review, PR #70: the import gate must not be
        // released before persisting, or a concurrent register
        // of the same alert misses it and fails on the index.
        var blocking = new BlockingUnitOfWork();
        var coordinator = new FakeCurrentActor(
            Guid.NewGuid(), ActorRole.EleosCoordinador,
            Scopes.CoordinationManage);
        var import = new ImportExternalAlertsHandler(
            [new FakePredictionSource("AEMET", [DanaAlert()])],
            _alerts, blocking, _clock, coordinator);
        var importTask = import.HandleAsync();
        await blocking.SaveStarted.Task.WaitAsync(
            TimeSpan.FromSeconds(5));

        var register = new RegisterExternalAlertHandler(
            _alerts, _providers, new FakeUnitOfWork(), _clock,
            coordinator);
        var registerTask = register.HandleAsync(
            new RegisterExternalAlertCommand(DanaAlert()));
        // Still gated: registration cannot complete mid-save.
        var finishedFirst = await Task.WhenAny(
            registerTask, Task.Delay(200));
        Assert.NotSame(registerTask, finishedFirst);

        blocking.ReleaseSave.TrySetResult();
        var imported = await importTask;
        var registered = await registerTask;
        Assert.True(imported.IsSuccess);
        Assert.Equal(1, imported.Value.Registered);
        Assert.True(registered.IsSuccess);
        Assert.True(registered.Value.Duplicate);
        Assert.Single(_alerts.Store);
    }

    [Fact]
    public async Task Catalog_CatastropheGuidance_SourceReferralAndNoPositions()
    {
        var handler = new GetIncidentCatalogHandler(
            new FakeCurrentActor(_monitorId, ActorRole.Monitor,
                Scopes.CasesReport));
        var result = await handler.HandleAsync(
            new GetIncidentCatalogQuery(Layer: IncidentLayer.Catastrophe));

        Assert.True(result.IsSuccess);
        Assert.Equal(6, result.Value.Types.Count);
        var guidance = string.Join(" ",
            result.Value.Types.SelectMany(t => t.Guidance));
        Assert.Contains("list_external_alerts", guidance);
        Assert.Contains("never publishes lists", guidance);
        Assert.Contains("Never report positions of armed actors", guidance);
    }
}
