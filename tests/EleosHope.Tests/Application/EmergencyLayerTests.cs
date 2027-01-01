using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.Features.Providers;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Microsoft.Extensions.Options;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Slice 4 of the ontology (Arlex, 2027-01-01): emergency and
/// healthcare layer complete, with the social services of each
/// locality. Official actors are members of the network by
/// territory and geographic competence, with a verified
/// institutional profile; coordination is by layers — an emergency
/// incident is reported to actors of its layer and zone, not to
/// everyone nearby — and with immediate risk the official referral
/// of the territory comes first, never delayed.
/// Case point: Benimàmet, Valencia (39.5028,-0.4186).
/// </summary>
public class EmergencyLayerTests
{
    private static readonly DateTimeOffset Now =
        new(2027, 1, 1, 2, 35, 0, TimeSpan.Zero);
    private readonly Guid _monitorId = Guid.NewGuid();
    private readonly FakeCareCaseRepository _cases = new();
    private readonly FakeProviderRepository _providers = new();
    private readonly FakeActorRepository _actors = new();
    private readonly FakeCommitmentRepository _commitments = new();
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
        Territory? territory = null,
        UrgencyLevel urgency = UrgencyLevel.Critical)
    {
        var careCase = CareCase.Report(
            _monitorId, GeoPoint.Create(39.5028, -0.4186).Value,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(urgency), Consent.Unknown(), Now,
            type, language: "es", variables: variables,
            territory: territory ?? Valencia()).Value;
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
        IncidentLayer[]? layers = null, double lat = 39.5100)
    {
        var provider = SeedProvider(
            name, resource, lat, ProviderKind.PublicService);
        var declared = provider.DeclareInstitutionalProfile(
            kind, territory ?? Valencia(),
            layers ?? [IncidentLayer.Emergency]);
        Assert.True(declared.IsSuccess);
        if (verified)
            Assert.True(provider.DecideInstitutionalProfile(
                Guid.NewGuid(), Now, approve: true).IsSuccess);
        return provider;
    }

    [Fact]
    public async Task Injured_NearbyVolunteerNotNotified_VerifiedHealthOfTerritoryIs()
    {
        var caseId = SeedCase(
            IncidentEventType.InjuredOrUnconscious, NeedType.Healthcare,
            [new IncidentVariableInput("conscious", BoolValue: false)]);
        // A church two streets away with healthcare capacity: layer
        // Individual/Family, so an emergency-only incident is not
        // reported to it however near it is.
        SeedProvider("Iglesia cercana", ResourceType.Healthcare, lat: 39.5029);
        var health = SeedInstitution(
            "Servicio de salud Valencia", OfficialServiceKind.Health,
            ResourceType.Healthcare);

        var result = await Coordinator().HandleAsync(
            new CoordinateCaseCommand(caseId));

        Assert.True(result.IsSuccess);
        var proposed = Assert.Single(result.Value.ProposedCommitmentIds);
        Assert.Equal(health.Id, _commitments.Store[proposed].ProviderId);
        Assert.Single(_commitments.Store.Values);
    }

    [Fact]
    public async Task Injured_OnlyNearbyVolunteer_HonestLayerState_NobodyNotified()
    {
        var caseId = SeedCase(
            IncidentEventType.InjuredOrUnconscious, NeedType.Healthcare,
            [new IncidentVariableInput("conscious", BoolValue: true)]);
        SeedProvider("Iglesia cercana", ResourceType.Healthcare, lat: 39.5029);

        var result = await Coordinator().HandleAsync(
            new CoordinateCaseCommand(caseId));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.ProposedCommitmentIds);
        Assert.Equal("no_providers", result.Value.Coverage.State);
        Assert.Contains("no de la capa o el territorio",
            result.Value.Coverage.Message);
        Assert.Empty(_commitments.Store);
    }

    [Fact]
    public async Task PendingInstitution_ReceivesNothingUntilVerified()
    {
        var caseId = SeedCase(
            IncidentEventType.InjuredOrUnconscious, NeedType.Healthcare,
            [new IncidentVariableInput("conscious", BoolValue: true)]);
        var pending = SeedInstitution(
            "Bomberos declarados", OfficialServiceKind.FireAndRescue,
            ResourceType.Healthcare, verified: false);
        Assert.Equal(
            InstitutionalVerificationStatus.PendingVerification,
            pending.InstitutionalStatus);
        Assert.DoesNotContain(
            IncidentLayer.Emergency, pending.EffectiveAttendingLayers);

        var before = await Coordinator().HandleAsync(
            new CoordinateCaseCommand(caseId));
        Assert.Empty(before.Value.ProposedCommitmentIds);

        Assert.True(pending.DecideInstitutionalProfile(
            Guid.NewGuid(), Now, approve: true).IsSuccess);
        var after = await Coordinator().HandleAsync(
            new CoordinateCaseCommand(caseId));
        var proposed = Assert.Single(after.Value.ProposedCommitmentIds);
        Assert.Equal(pending.Id, _commitments.Store[proposed].ProviderId);
    }

    [Fact]
    public async Task VerifiedInstitutionOfAnotherTerritory_NotNotified()
    {
        var caseId = SeedCase(
            IncidentEventType.InjuredOrUnconscious, NeedType.Healthcare,
            [new IncidentVariableInput("conscious", BoolValue: true)]);
        SeedInstitution(
            "Salud Madrid", OfficialServiceKind.Health,
            ResourceType.Healthcare,
            Territory.Create("España", "Madrid", "Madrid", "28001").Value);

        var result = await Coordinator().HandleAsync(
            new CoordinateCaseCommand(caseId));

        Assert.Empty(result.Value.ProposedCommitmentIds);
        Assert.Contains("no de la capa o el territorio",
            result.Value.Coverage.Message);
    }

    [Fact]
    public async Task UrgentLocalSocialNeed_SocialServicesAttend_FireServiceDoesNot()
    {
        var caseId = SeedCase(
            IncidentEventType.UrgentLocalSocialNeed, NeedType.Presence,
            urgency: UrgencyLevel.High);
        SeedInstitution(
            "Bomberos Valencia", OfficialServiceKind.FireAndRescue,
            ResourceType.Presence, lat: 39.5030);
        var social = SeedInstitution(
            "Servicios sociales Valencia",
            OfficialServiceKind.SocialServices,
            ResourceType.Presence, lat: 39.5200);

        var result = await Coordinator().HandleAsync(
            new CoordinateCaseCommand(caseId));

        var proposed = Assert.Single(result.Value.ProposedCommitmentIds);
        Assert.Equal(social.Id, _commitments.Store[proposed].ProviderId);
    }

    [Fact]
    public async Task DeclareAndVerify_ThroughHandlers_VolunteerCannotVerify()
    {
        var actor = Actor.RegisterVolunteer(
            "subject-1", "Servicios Sociales", "Ayuntamiento",
            "Valencia", Now).Value;
        _actors.Store[actor.Id] = actor;

        var declare = new DeclareInstitutionalProfileHandler(
            _providers, _actors, new FakeUnitOfWork(),
            new FakeCurrentActor(actor.Id, ActorRole.Volunteer,
                Scopes.CapacityPublish));
        var declared = await declare.HandleAsync(
            new DeclareInstitutionalProfileCommand(
                OfficialServiceKind.SocialServices,
                "España", "Comunitat Valenciana", "Valencia", "460",
                [IncidentLayer.Individual, IncidentLayer.Emergency]));
        Assert.True(declared.IsSuccess);
        Assert.Equal(
            InstitutionalVerificationStatus.PendingVerification,
            declared.Value.Status);
        Assert.DoesNotContain(
            IncidentLayer.Emergency, declared.Value.EffectiveAttendingLayers);
        Assert.Contains("pendiente de verificación",
            declared.Value.HumanState);

        var volunteerVerify = new VerifyInstitutionalProfileHandler(
            _providers, new FakeUnitOfWork(), _clock,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.Volunteer,
                Scopes.CoordinationManage));
        var refused = await volunteerVerify.HandleAsync(
            new VerifyInstitutionalProfileCommand(
                declared.Value.ProviderId, Approve: true));
        Assert.True(refused.IsFailure);

        var verify = new VerifyInstitutionalProfileHandler(
            _providers, new FakeUnitOfWork(), _clock,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
                Scopes.CoordinationManage));
        var verified = await verify.HandleAsync(
            new VerifyInstitutionalProfileCommand(
                declared.Value.ProviderId, Approve: true,
                "Identidad comprobada fuera de Eleos."));
        Assert.True(verified.IsSuccess);
        Assert.Equal(
            InstitutionalVerificationStatus.Verified, verified.Value.Status);
        Assert.Contains(
            IncidentLayer.Emergency, verified.Value.EffectiveAttendingLayers);
    }

    [Fact]
    public void Declare_WithoutTerritoryOrEmergencyLayer_Rejected()
    {
        var provider = Provider.Register(
            Guid.NewGuid(), ProviderKind.PublicService, "Servicio").Value;

        Assert.True(provider.DeclareInstitutionalProfile(
            OfficialServiceKind.Health, Territory.Empty,
            [IncidentLayer.Emergency]).IsFailure);
        Assert.True(provider.DeclareInstitutionalProfile(
            OfficialServiceKind.Health, Valencia(),
            [IncidentLayer.Individual]).IsFailure);
        Assert.Equal(
            InstitutionalVerificationStatus.None,
            provider.InstitutionalStatus);
    }

    [Fact]
    public void RedeclareVerifiedProfile_ReturnsToPending()
    {
        var provider = SeedInstitution(
            "Salud Valencia", OfficialServiceKind.Health,
            ResourceType.Healthcare);
        Assert.Contains(
            IncidentLayer.Emergency, provider.EffectiveAttendingLayers);

        Assert.True(provider.DeclareInstitutionalProfile(
            OfficialServiceKind.Health,
            Territory.Create("España", null, "Torrent", null).Value,
            [IncidentLayer.Emergency]).IsSuccess);

        Assert.Equal(
            InstitutionalVerificationStatus.PendingVerification,
            provider.InstitutionalStatus);
        Assert.DoesNotContain(
            IncidentLayer.Emergency, provider.EffectiveAttendingLayers);
    }

    [Fact]
    public async Task CreateCase_Injured_ReferralFirst_AndTerritoryStored()
    {
        var handler = new CreateCaseHandler(
            _cases, new FakeUnitOfWork(), _events, _clock,
            new FakeCurrentActor(_monitorId, ActorRole.Monitor,
                Scopes.CasesReport));
        var result = await handler.HandleAsync(new CreateCaseCommand(
            39.5028, -0.4186, "Benimàmet", 1, UrgencyLevel.Critical,
            ConsentStatus.Unknown,
            [new NeedInput(NeedType.Healthcare, 1)], [],
            Layer: IncidentLayer.Emergency,
            EventType: IncidentEventType.InjuredOrUnconscious,
            Language: "es",
            Variables:
            [new IncidentVariableInput("conscious", BoolValue: false)],
            TerritoryCountry: "España",
            TerritoryRegion: "Comunitat Valenciana",
            TerritoryLocality: "Valencia",
            TerritoryPostalCode: "46035"));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.OfficialReferralRequired);
        Assert.NotNull(result.Value.OfficialReferralGuidance);
        Assert.Equal(
            result.Value.OfficialReferralGuidance,
            result.Value.Logistics.NextSteps[0]);
        Assert.Equal("Valencia", result.Value.PublicView.TerritoryLocality);
        Assert.Equal(
            "46035", _cases.Store[result.Value.CaseId].Territory.PostalCode);
    }

    [Fact]
    public async Task CreateCase_UrgentSocialNeed_NoImmediateReferral()
    {
        var handler = new CreateCaseHandler(
            _cases, new FakeUnitOfWork(), _events, _clock,
            new FakeCurrentActor(_monitorId, ActorRole.Monitor,
                Scopes.CasesReport));
        var result = await handler.HandleAsync(new CreateCaseCommand(
            39.5028, -0.4186, "Benimàmet", 2, UrgencyLevel.High,
            ConsentStatus.Granted,
            [new NeedInput(NeedType.Presence, 1)], [],
            Layer: IncidentLayer.Emergency,
            EventType: IncidentEventType.UrgentLocalSocialNeed,
            TerritoryCountry: "España", TerritoryLocality: "Valencia"));

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.OfficialReferralRequired);
        Assert.Null(result.Value.OfficialReferralGuidance);
        Assert.Contains(result.Value.Logistics.NextSteps,
            step => step.Contains("official services of the territory"));
    }

    [Fact]
    public async Task CaseStatus_Injured_ReferralIsFirstNextStep()
    {
        var caseId = SeedCase(
            IncidentEventType.InjuredOrUnconscious, NeedType.Healthcare,
            [new IncidentVariableInput("conscious", BoolValue: false)]);
        var handler = new GetCaseStatusHandler(
            _cases, _commitments, _providers, _actors, _clock,
            new FakeCurrentActor(_monitorId, ActorRole.Monitor,
                Scopes.CasesReadOwn),
            Options.Create(new CoverageOptions()));

        var result = await handler.HandleAsync(new GetCaseStatusQuery(caseId));

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.OfficialReferralRequired);
        Assert.Contains("emergency number first",
            result.Value.Logistics.NextSteps[0]);
    }

    [Fact]
    public async Task ReportsCatalog_EmergencyHiddenFromVolunteer_VisibleToInstitutionAndReporter()
    {
        var caseId = SeedCase(
            IncidentEventType.InjuredOrUnconscious, NeedType.Healthcare,
            [new IncidentVariableInput("conscious", BoolValue: true)]);
        var volunteer = SeedProvider(
            "Vecina", ResourceType.Healthcare, kind: ProviderKind.Person);
        var health = SeedInstitution(
            "Salud Valencia", OfficialServiceKind.Health,
            ResourceType.Healthcare);

        async Task<ReportsCatalogResponse> CatalogFor(Guid actorId) =>
            (await new ReportsCatalogHandler(
                _cases, _actors, _clock,
                new FakeCurrentActor(actorId, ActorRole.Volunteer,
                    Scopes.CasesReadOwn),
                _providers)
            .HandleAsync(new ReportsCatalogQuery())).Value;

        Assert.Empty((await CatalogFor(volunteer.ActorId)).Items);
        Assert.Contains((await CatalogFor(health.ActorId)).Items,
            item => item.CaseId == caseId);
        Assert.Contains((await CatalogFor(_monitorId)).Items,
            item => item.CaseId == caseId);
    }

    [Fact]
    public async Task ReserveResource_LayerGuard_RefusesVolunteer_AllowsVerifiedHealth()
    {
        var caseId = SeedCase(
            IncidentEventType.InjuredOrUnconscious, NeedType.Healthcare,
            [new IncidentVariableInput("conscious", BoolValue: true)]);
        var volunteer = SeedProvider(
            "Iglesia", ResourceType.Healthcare);
        var health = SeedInstitution(
            "Salud Valencia", OfficialServiceKind.Health,
            ResourceType.Healthcare);
        var reserve = new ReserveResourceHandler(
            _cases, _providers, _commitments, new FakeUnitOfWork(),
            _events, _clock,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
                Scopes.CoordinationManage));
        CommitmentLegInput[] legs =
            [new(Guid.NewGuid(), "Atender", Now.AddHours(1))];

        var refused = await reserve.HandleAsync(new ReserveResourceCommand(
            caseId, volunteer.Id, volunteer.CapacityOffers.First().Id,
            1, legs, Now.AddMinutes(15)));
        Assert.True(refused.IsFailure);
        Assert.Equal("provider.layer_territory", refused.Error.Code);

        var allowed = await reserve.HandleAsync(new ReserveResourceCommand(
            caseId, health.Id, health.CapacityOffers.First().Id,
            1, legs, Now.AddMinutes(15)));
        Assert.True(allowed.IsSuccess);
    }

    [Fact]
    public async Task FindResources_WithIncidentContext_FiltersByLayerAndTerritory()
    {
        SeedProvider("Iglesia", ResourceType.Healthcare, lat: 39.5029);
        var health = SeedInstitution(
            "Salud Valencia", OfficialServiceKind.Health,
            ResourceType.Healthcare);
        var find = new FindResourcesHandler(
            _providers, _actors, _clock,
            new FakeCurrentActor(Guid.NewGuid(), ActorRole.EleosCoordinador,
                Scopes.CoordinationManage));

        // The health institution's competence (Valencia()) names
        // region and postal code, so the incident territory must
        // name them too: strict cover never treats a missing
        // level as proof (PR #70).
        var result = await find.HandleAsync(new FindResourcesQuery(
            ResourceType.Healthcare, 39.5028, -0.4186,
            EventType: IncidentEventType.InjuredOrUnconscious,
            AttendingLayers: [IncidentLayer.Emergency],
            TerritoryCountry: "España",
            TerritoryRegion: "Comunitat Valenciana",
            TerritoryLocality: "Valencia",
            TerritoryPostalCode: "46035"));

        Assert.True(result.IsSuccess);
        var candidate = Assert.Single(result.Value);
        Assert.Equal(health.Id, candidate.ProviderId);
    }

    [Fact]
    public void Territory_Covers_AccentsPostalPrefixAndMismatch()
    {
        var competence = Territory.Create(
            "España", null, "València", "460").Value;
        Assert.True(competence.Covers(Territory.Create(
            "espana", null, "VALENCIA", "46035").Value));
        Assert.False(competence.Covers(Territory.Create(
            "España", null, "Torrent", "46900").Value));
        // Unnamed incident levels do not exclude: the located
        // service area decides those.
        Assert.True(competence.Covers(Territory.Empty));
        Assert.True(Territory.Empty.Covers(Valencia()));
    }

    [Fact]
    public async Task IndividualLayer_CommunityProviderStillProposed()
    {
        var caseId = SeedCase(
            IncidentEventType.FoodWater, NeedType.Food,
            urgency: UrgencyLevel.Medium);
        var church = SeedProvider("Iglesia", ResourceType.Food);

        var result = await Coordinator().HandleAsync(
            new CoordinateCaseCommand(caseId));

        var proposed = Assert.Single(result.Value.ProposedCommitmentIds);
        Assert.Equal(church.Id, _commitments.Store[proposed].ProviderId);
    }
}
