using System.Security.Claims;
using EleosHope.Api.Endpoints;
using EleosHope.Api.Security;
using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Tests.Application;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// Eleos-served console (Arlex, 2026-12-31: «este tipo de consola
/// por especificaciones no funciona»; Blazor frontend 2027-01-01).
/// One console served by Eleos at /consola, identical for
/// everyone; the agent presents it and stays for chat. The host
/// page paints only the confirmed session facts; components
/// render header logo + authenticated user only, the flow by real
/// states, silent updates without repainting, buttons to real
/// endpoints, identity from the session confirmed at
/// join/authorise — no manual volunteer login, no password.
/// </summary>
public sealed class ConsoleEndpointsTests
{
    [Fact]
    public void SignedInPage_BlazorHost_SessionMetaOnly()
    {
        // Blazor console (Arlex, 2027-01-01): the server paints
        // only the confirmed session facts into meta tags; the
        // components render header logo + user, flow, map and
        // footer navigation and call the real endpoints.
        var page = ConsoleEndpoints.BuildConsolePage(
            true, "Arlex", "arlex@example.org", "token-123");

        Assert.Contains("<title>Mi consola · Eleos Hope</title>", page);
        Assert.Contains("<base href=\"/consola/\">", page);
        Assert.Contains("name=\"eleos-page\" content=\"consola\"", page);
        Assert.Contains("name=\"eleos-signed-in\" content=\"1\"", page);
        Assert.Contains("name=\"eleos-display-name\" content=\"Arlex\"", page);
        Assert.Contains("name=\"eleos-email\" content=\"arlex@example.org\"", page);
        Assert.Contains("name=\"eleos-antiforgery\" content=\"token-123\"", page);
        Assert.Contains("name=\"eleos-pass-rejected\" content=\"0\"", page);
        Assert.Contains("/_content/MudBlazor/MudBlazor.min.css", page);
        Assert.Contains("/_content/MudBlazor/MudBlazor.min.js", page);
        Assert.Contains("/consola/_framework/blazor.webassembly.js", page);
        Assert.Contains("Cargando tu consola", page);
        // No credential fields, ever.
        Assert.DoesNotContain("type=\"password\"", page);
        Assert.DoesNotContain("type=\"email\"", page);
        Assert.DoesNotContain("innerHTML", page);
    }

    [Fact]
    public void AnonymousPage_BlazorHost_NoSessionMeta()
    {
        var page = ConsoleEndpoints.BuildConsolePage(false, null, null, null);

        Assert.Contains("name=\"eleos-signed-in\" content=\"0\"", page);
        Assert.Contains("name=\"eleos-pass-rejected\" content=\"0\"", page);
        Assert.Contains("href=\"/unirse\"", page);
        Assert.Contains("href=\"/consola\" target=\"_top\"", page);
        Assert.DoesNotContain("type=\"password\"", page);
    }

    [Fact]
    public void Spec_CarriesBlazorConsoleContract()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(
            "https://mcp.eleoshope.org/mcp", "https://auth.eleoshope.org");
        var flat = string.Join(" ", spec.Split(
            (char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal("4.17", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("frontend de la consola en Blazor", flat);
        Assert.Contains("MudBlazor", flat);
        Assert.Contains("estado reactivo", flat);
        Assert.Contains("cada botón a su endpoint real", flat);
        Assert.Contains("actualización silenciosa", flat);
        Assert.Contains("C-34 Consola Blazor", flat);
        // The flow literals the components paint stay specified.
        Assert.Contains("Eleos está buscando ayuda", flat);
        Assert.Contains("Ruta orientativa", flat);
        Assert.Contains("© OpenStreetMap", flat);
    }

    [Fact]
    public async Task ClaimsTransformation_WebSessionCarriesActorAndMandateScopes()
    {
        var now = new DateTimeOffset(2026, 12, 31, 2, 0, 0, TimeSpan.Zero);
        var actor = Actor.RegisterVolunteer(
            "subject-1", "Arlex", null, "Benimàmet", now).Value;
        actor.GrantMandate("personal-agent", RoleScopes.For(actor.Role), now);
        var actors = new FakeActorRepository();
        actors.Store[actor.Id] = actor;
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "subject-1")], "Cookies"));

        var transformed = await new ActorClaimsTransformation(actors)
            .TransformAsync(principal);

        Assert.Equal(actor.Id.ToString(),
            transformed.FindFirstValue(EleosClaims.ActorId));
        var scopes = transformed.FindAll(EleosClaims.Scope)
            .Select(c => c.Value).ToList();
        Assert.Contains(Scopes.CasesReadOwn, scopes);
        Assert.Contains(Scopes.CommitmentsRespond, scopes);
        Assert.DoesNotContain(Scopes.CoordinationManage, scopes);
    }

    [Fact]
    public async Task ClaimsTransformation_SuspendedActorGetsNoScopes()
    {
        var now = new DateTimeOffset(2026, 12, 31, 2, 0, 0, TimeSpan.Zero);
        var actor = Actor.RegisterVolunteer(
            "subject-2", "Suspendido", null, null, now).Value;
        actor.GrantMandate("personal-agent", RoleScopes.For(actor.Role), now);
        actor.Suspend(Guid.NewGuid(), now);
        var actors = new FakeActorRepository();
        actors.Store[actor.Id] = actor;
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "subject-2")], "Cookies"));

        var transformed = await new ActorClaimsTransformation(actors)
            .TransformAsync(principal);

        Assert.Empty(transformed.FindAll(EleosClaims.Scope));
    }
}
