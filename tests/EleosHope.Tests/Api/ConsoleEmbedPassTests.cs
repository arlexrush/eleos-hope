using EleosHope.Api.Endpoints;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Identity;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Tests.Application;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// One-time embed pass (Arlex, 2026-12-31 03:34): the session
/// survives the embed through a temporary single-use pass tied to
/// the owner's mandate, redeemed inside the frame; top-level link
/// when the platform cannot embed. Short expiry, exactly one
/// redemption, audit row, and no identity in the URL beyond the pass.
/// </summary>
public sealed class ConsoleEmbedPassTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 31, 3, 34, 0, TimeSpan.Zero);

    private static (Actor Actor, FakeActorRepository Actors,
        FakeConsoleEmbedPassRepository Passes) Setup(bool withMandate = true)
    {
        var actor = Actor.RegisterVolunteer(
            "subject-1", "Arlex", null, "Benimàmet", Now).Value;
        if (withMandate)
            actor.GrantMandate("personal-agent",
                [Scopes.CasesReadOwn, Scopes.CommitmentsRespond], Now);
        var actors = new FakeActorRepository();
        actors.Store[actor.Id] = actor;
        return (actor, actors, new FakeConsoleEmbedPassRepository());
    }

    private static IssueConsoleEmbedPassHandler Handler(
        FakeActorRepository actors, FakeConsoleEmbedPassRepository passes,
        Guid actorId, params string[] scopes) =>
        new(actors, passes, new FakeUnitOfWork(), new FakeClock(Now),
            new FakeCurrentActor(actorId,
                ActorRole.Monitor | ActorRole.Provider, scopes));

    [Fact]
    public async Task Issue_StoresOnlyHash_TiedToMandate_ShortExpiry()
    {
        var (actor, actors, passes) = Setup();
        var result = await Handler(actors, passes, actor.Id,
            Scopes.CasesReadOwn, Scopes.CommitmentsRespond).HandleAsync();

        Assert.True(result.IsSuccess);
        Assert.StartsWith("/consola?pase=", result.Value.Path);
        // The URL carries the pass and nothing else: no identity.
        Assert.DoesNotContain("Arlex", result.Value.Path);
        Assert.DoesNotContain(actor.Id.ToString(), result.Value.Path);
        Assert.Equal(Now + ConsoleEmbedPass.Lifetime, result.Value.ExpiresAtUtc);
        Assert.True(ConsoleEmbedPass.Lifetime <= TimeSpan.FromMinutes(10));

        var stored = Assert.Single(passes.Store);
        var pass = result.Value.Path["/consola?pase=".Length..];
        Assert.NotEqual(pass, stored.TokenHash);
        Assert.Equal(IssueConsoleEmbedPassHandler.Hash(pass), stored.TokenHash);
        Assert.Equal(actor.Id, stored.ActorId);
        Assert.Equal(actor.Mandates.Single().Id, stored.MandateId);
        Assert.Null(stored.RedeemedAt);
    }

    [Fact]
    public async Task Redeem_ExactlyOnce_ThenNeverAgain()
    {
        var (actor, actors, passes) = Setup();
        var issued = await Handler(actors, passes, actor.Id,
            Scopes.CasesReadOwn, Scopes.CommitmentsRespond).HandleAsync();
        var hash = IssueConsoleEmbedPassHandler.Hash(
            issued.Value.Path["/consola?pase=".Length..]);

        var first = await passes.TryRedeemByHashAsync(hash, Now.AddMinutes(1));
        Assert.NotNull(first);
        Assert.Equal(Now.AddMinutes(1), first.RedeemedAt);

        var second = await passes.TryRedeemByHashAsync(hash, Now.AddMinutes(2));
        Assert.Null(second);
    }

    [Fact]
    public async Task Redeem_ExpiredOrUnknown_Null()
    {
        var (actor, actors, passes) = Setup();
        var issued = await Handler(actors, passes, actor.Id,
            Scopes.CasesReadOwn, Scopes.CommitmentsRespond).HandleAsync();
        var hash = IssueConsoleEmbedPassHandler.Hash(
            issued.Value.Path["/consola?pase=".Length..]);

        Assert.Null(await passes.TryRedeemByHashAsync(
            hash, Now + ConsoleEmbedPass.Lifetime + TimeSpan.FromSeconds(1)));
        Assert.Null(await passes.TryRedeemByHashAsync(
            IssueConsoleEmbedPassHandler.Hash("no-existe"), Now));
    }

    [Fact]
    public async Task Issue_WithoutActiveMandateOrScopes_FailsClosed()
    {
        var (actor, actors, passes) = Setup(withMandate: false);
        var noMandate = await Handler(actors, passes, actor.Id,
            Scopes.CasesReadOwn, Scopes.CommitmentsRespond).HandleAsync();
        Assert.True(noMandate.IsFailure);
        Assert.Empty(passes.Store);

        var (actor2, actors2, passes2) = Setup();
        var missingScope = await Handler(actors2, passes2, actor2.Id,
            Scopes.CasesReadOwn).HandleAsync();
        Assert.True(missingScope.IsFailure);
        Assert.Empty(passes2.Store);
    }

    [Fact]
    public void PassRejectedPage_Honest_TopLevelOpenOffered()
    {
        var page = ConsoleEndpoints.BuildConsolePage(
            false, null, null, null, passRejected: true);
        // The Blazor host carries the rejection in meta and
        // paints «Ese pase ya no vale» itself before the
        // components load, so a failed WebAssembly start never
        // leaves an eternal loading line (spec C-18).
        Assert.Contains("name=\"eleos-pass-rejected\" content=\"1\"", page);
        Assert.Contains("Ese pase ya no vale", page);
        Assert.Contains("name=\"eleos-signed-in\" content=\"0\"", page);
        Assert.Contains("href=\"/consola\" target=\"_top\"", page);
        Assert.Contains("Abrir mi consola", page);
        Assert.DoesNotContain("type=\"password\"", page);
    }

    [Fact]
    public void Spec_CarriesEmbedPassContract()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(
            "https://mcp.eleoshope.org/mcp", "https://auth.eleoshope.org");
        Assert.Equal("4.13", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("pase de un solo uso", spec);
        Assert.Contains("get_console_embed_link", spec);
        Assert.Contains("caduca en minutos, se canjea", spec);
        Assert.Contains("exactamente una vez dentro del marco", spec);
        Assert.Contains("ni nombre, ni correo, ni cuenta", spec);
        Assert.Contains("«Ese pase ya no vale»", spec);
        Assert.Contains("arriba del", spec);
        Assert.Contains("C-18", spec);
    }
}
