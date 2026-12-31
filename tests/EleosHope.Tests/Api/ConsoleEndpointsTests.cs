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
/// por especificaciones no funciona»). One console served by Eleos
/// at /consola, identical for everyone; the agent presents it and
/// stays for chat. Header is logo + authenticated user only, the
/// flow advances by real states, updates are silent datum by datum
/// into keyed nodes (never a page repaint), buttons map to real
/// endpoints, and identity comes from the session confirmed at
/// join/authorise — no manual volunteer login, no password.
/// </summary>
public sealed class ConsoleEndpointsTests
{
    [Fact]
    public void SignedInPage_HeaderLogoAndUserOnly_FlowShell()
    {
        var page = ConsoleEndpoints.BuildConsolePage(
            true, "Arlex", "arlex@example.org", "token-123");

        Assert.Contains("Eleos Hope", page);
        Assert.Contains("<strong>Arlex</strong>", page);
        Assert.Contains("arlex@example.org", page);
        Assert.DoesNotContain("Sin sesión", page);
        Assert.DoesNotContain("Cerrar sesión", page);
        Assert.DoesNotContain("Cambiar de cuenta", page);
        Assert.Contains("id=\"flujos\"", page);
        Assert.Contains("href=\"/unirse\"", page);
        Assert.Contains("Conectar a mi gente", page);
        // Footer pages (2026-12-31): Consola | Recursos | Reportes | Página.
        Assert.Contains("data-view=\"recursos\"", page);
        Assert.Contains("data-view=\"reportes\"", page);
        Assert.Contains("Recursos disponibles", page);
        Assert.Contains("Reportes emitidos", page);
        Assert.Contains("/consola/recursos", page);
        Assert.Contains("/consola/reportes", page);
        Assert.Contains("Tu ficha de oferta", page);
        Assert.Contains("Dirección precisa de los recursos", page);
        Assert.Contains("Confirmar aceptación", page);
        // No credential fields, ever.
        Assert.DoesNotContain("type=\"password\"", page);
        Assert.DoesNotContain("type=\"email\"", page);
    }

    [Fact]
    public void AnonymousPage_HonestNoSession_JoinAndTopLevelOpen()
    {
        var page = ConsoleEndpoints.BuildConsolePage(false, null, null, null);

        Assert.Contains("Sin sesión", page);
        Assert.Contains("Autoriza a tu agente", page);
        Assert.Contains("Dos puertas, una consola", page);
        Assert.Contains("href=\"/unirse\"", page);
        Assert.Contains("href=\"/consola\" target=\"_top\"", page);
        Assert.DoesNotContain("type=\"password\"", page);
    }

    [Fact]
    public void Script_SilentKeyedUpdates_NeverRepaintsPage()
    {
        var page = ConsoleEndpoints.BuildConsolePage(true, "Arlex", null, "t");

        // Keyed nodes kept across polls; only changed data is written.
        Assert.Contains("new Map()", page);
        Assert.Contains("cards.get(inc.caseId)", page);
        Assert.Contains("setText", page);
        Assert.Contains("dataset.sig", page);
        // The old failure mode: rebuilding the whole view each poll.
        Assert.DoesNotContain("innerHTML", page);
        Assert.DoesNotContain("location.reload", page);
        // Real data and real action endpoints only.
        Assert.Contains("/consola/datos", page);
        Assert.Contains("/consola/compromisos/", page);
        Assert.Contains("RequestVerificationToken", page);
        // Flow steps and orientative route, literal.
        Assert.Contains("Eleos está buscando ayuda", page);
        Assert.Contains("Salida confirmada · en camino", page);
        Assert.Contains("Ruta orientativa", page);
        Assert.Contains("Sin ayuda en curso.", page);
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
