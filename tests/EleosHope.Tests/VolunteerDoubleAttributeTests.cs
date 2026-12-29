using EleosHope.Api.Endpoints;
using EleosHope.Api.Security;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.Features.Providers;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Tests.Application;
using Xunit;

namespace EleosHope.Tests;

/// <summary>
/// Double volunteer attribute (Arlex, 2026-12-19): every volunteer is
/// monitor AND provider by default; offering/reporting nothing is fine,
/// the attribute stays. Eleos_Coordinador is the coordinating software
/// itself, Administrator the owner's bootstrap key — neither is granted
/// at registration and coordination stays closed to volunteers.
/// </summary>
public sealed class VolunteerDoubleAttributeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NewVolunteer_HasBothAttributesAndUnionScopes()
    {
        var actor = Actor.RegisterVolunteer(
            "subject-new", "Nueva voluntaria", null, "Benimàmet", Now).Value;

        Assert.Equal(ActorRole.Volunteer, actor.Role);
        Assert.True(actor.Role.IsVolunteer());
        Assert.False(actor.Role.Has(ActorRole.EleosCoordinador));
        Assert.False(actor.Role.Has(ActorRole.Administrator));

        var scopes = RoleScopes.For(actor.Role);
        Assert.Contains(Scopes.CasesReport, scopes);
        Assert.Contains(Scopes.CasesReadOwn, scopes);
        Assert.Contains(Scopes.CapacityPublish, scopes);
        Assert.Contains(Scopes.CommitmentsRespond, scopes);
        Assert.Contains(Scopes.SituationReadAggregate, scopes);
        Assert.DoesNotContain(Scopes.CoordinationManage, scopes);
    }

    [Fact]
    public async Task Volunteer_CanReportCaseAndPublishCapacity_WithNoExtraStep()
    {
        var actor = Actor.RegisterVolunteer(
            "subject-both", "Voluntario", null, "Campanar", Now).Value;
        // The empty provider profile created at registration.
        var provider = Provider.Register(actor.Id, ProviderKind.Person, actor.DisplayName).Value;
        var providers = new FakeProviderRepository();
        providers.Store[provider.Id] = provider;
        var current = new FakeCurrentActor(
            actor.Id, actor.Role, [.. RoleScopes.For(actor.Role)]);

        var publish = new PublishCapacityHandler(
            providers, new FakeActorRepository(), new FakeUnitOfWork(), new FakeEventPublisher(),
            new FakeClock(Now), current);
        var published = await publish.HandleAsync(new PublishCapacityCommand(
            provider.Id, null, ResourceType.Food, 5,
            Now.AddHours(-1), Now.AddHours(6), Now.AddHours(6),
            Address: "Benimàmet", Latitude: 39.47, Longitude: -0.39));
        Assert.True(published.IsSuccess);

        var create = new CreateCaseHandler(
            new FakeCareCaseRepository(), new FakeUnitOfWork(),
            new FakeEventPublisher(), new FakeClock(Now), current);
        var reported = await create.HandleAsync(new CreateCaseCommand(
            39.4898, -0.3992, "Campanar", 1, UrgencyLevel.High,
            ConsentStatus.Unknown, [new NeedInput(NeedType.Food, 1)], []));
        Assert.True(reported.IsSuccess);
    }

    [Fact]
    public async Task Volunteer_CannotReserve_CoordinationStaysClosed()
    {
        var actor = Actor.RegisterVolunteer(
            "subject-vol", "Voluntaria", null, null, Now).Value;
        var current = new FakeCurrentActor(
            actor.Id, actor.Role, [.. RoleScopes.For(actor.Role)]);
        var reserve = new ReserveResourceHandler(
            new FakeCareCaseRepository(), new FakeProviderRepository(),
            new FakeCommitmentRepository(), new FakeUnitOfWork(),
            new FakeEventPublisher(), new FakeClock(Now), current);

        var result = await reserve.HandleAsync(new ReserveResourceCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
            [new CommitmentLegInput(actor.Id, "Llevar comida", Now.AddHours(2))],
            Now.AddHours(3)));

        Assert.True(result.IsFailure);
        Assert.Equal("auth.forbidden", result.Error.Code);
    }

    [Theory]
    [InlineData(ActorRole.Monitor)]
    [InlineData(ActorRole.Provider)]
    public void LegacyAccount_GainsBothAttributes(ActorRole legacy)
    {
        // Simulate a pre-existing row materialised with the legacy value:
        // Register normalises, and EnsureVolunteerAttributes backfills.
        var actor = Actor.Register("subject-legacy", "Legacy", legacy).Value;
        Assert.Equal(ActorRole.Volunteer, actor.Role);
        Assert.False(actor.EnsureVolunteerAttributes());
    }

    [Fact]
    public void EleosCoordinador_PersistedNameAndLegacyParsing()
    {
        Assert.Equal("Eleos_Coordinador", ActorRole.EleosCoordinador.ToPersistedName());
        Assert.True(ActorRoleExtensions.TryParse("Eleos_Coordinador", out var visible));
        Assert.Equal(ActorRole.EleosCoordinador, visible);
        Assert.True(ActorRoleExtensions.TryParse("Coordinator", out var legacy));
        Assert.Equal(ActorRole.EleosCoordinador, legacy);
        Assert.True(ActorRoleExtensions.TryParse("Volunteer", out var volunteer));
        Assert.Equal(ActorRole.Volunteer, volunteer);
        Assert.False(ActorRoleExtensions.TryParse("None", out _));
        Assert.False(ActorRoleExtensions.TryParse("Monitor, Provider", out _));
        Assert.False(ActorRoleExtensions.TryParse("999", out _));
    }

    [Fact]
    public void ConsoleSpec_V112_CarriesDoubleAttributeAndEleosCoordinador()
    {
        Assert.Equal("1.38", OnboardingEndpoints.ConsoleSpecVersion);
        var spec = OnboardingEndpoints.BuildConsoleSpec(
            "https://mcp.eleoshope.org/mcp", "https://auth.eleoshope.org/");
        Assert.Contains("los dos atributos por defecto: monitor y", spec);
        Assert.Contains("No hay elección", spec);
        Assert.Contains("perfil de proveedor se crea vacío", spec);
        Assert.Contains("Eleos_Coordinador", spec);
        Assert.Contains("no un rol al que una persona se registra", spec);
        Assert.DoesNotContain("monitor o proveedor, con sus permisos", spec);

        var prompt = OnboardingEndpoints.BuildJoinPrompt(
            "https://mcp.eleoshope.org/mcp", "https://auth.eleoshope.org/");
        Assert.Contains("monitor y proveedor", prompt);
    }
}
