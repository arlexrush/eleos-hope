using System.Reflection;
using System.Security.Claims;
using System.Text;
using EleosHope.Api.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// Agent-owner binding (Arlex, 2026-12-29): a personal agent may
/// only ever authenticate in Eleos as its owner — e.g. this Muse
/// agent only as the Muse account owner, never as another Eleos
/// account. The server binds by mandate: while a DCR client has a
/// valid grant for one subject, authorizing it as a different
/// subject is rejected; the owner's express revocation (logout)
/// or grant expiry releases it. DCR registration is deliberately
/// not idempotent by client_name + redirect_uris: that pair is not
/// an identity (every Muse agent presents the same), so sharing
/// one client_id would lock other legitimate agents out.
/// </summary>
public class ClientRegistrationTests
{
    [Fact]
    public void OwnerBinding_FirstAuthorizationFixesTheOwner()
    {
        // No valid grants yet: the first account to authorize
        // becomes the owner this agent is bound to.
        Assert.True(AgentOwnerBinding.IsAllowed(
            "dcr-abc", "owner-subject", []));
        // The owner reauthorizing their own agent is fine.
        Assert.True(AgentOwnerBinding.IsAllowed(
            "dcr-abc", "owner-subject", ["owner-subject", "owner-subject"]));
    }

    [Fact]
    public void OwnerBinding_RejectsAnotherAccountWhileMandateValid()
    {
        Assert.False(AgentOwnerBinding.IsAllowed(
            "dcr-abc", "other-subject", ["owner-subject"]));
        Assert.False(AgentOwnerBinding.IsAllowed(
            "dcr-abc", "other-subject", ["other-subject", "owner-subject"]));
    }

    [Fact]
    public void UnknownClientRecovery_OnlyInterceptsOAuthEndpoints()
    {
        // Cached client_id unknown to this database (ID2052 dead
        // end, 2026-12-29): authorize/token get the standard
        // invalid_client recovery signal; everything else passes.
        Assert.True(UnknownClientRecovery.IsOAuthEndpoint("/connect/authorize"));
        Assert.True(UnknownClientRecovery.IsOAuthEndpoint("/connect/token"));
        Assert.False(UnknownClientRecovery.IsOAuthEndpoint("/connect/register"));
        Assert.False(UnknownClientRecovery.IsOAuthEndpoint("/unirse"));
        Assert.False(UnknownClientRecovery.IsOAuthEndpoint("/mcp"));
    }

    [Fact]
    public void UnknownClientRecovery_BrowserGetsHumanPage_AgentGetsInvalidClient()
    {
        Assert.True(UnknownClientRecovery.IsBrowserNavigation(
            "text/html,application/xhtml+xml"));
        Assert.False(UnknownClientRecovery.IsBrowserNavigation("application/json"));
        Assert.False(UnknownClientRecovery.IsBrowserNavigation(null));
    }

    [Fact]
    public void OwnerBinding_SeededSharedClientsAreNotBound()
    {
        // Binding a seeded/shared client to its first user would
        // lock out every other legitimate agent using it.
        Assert.True(AgentOwnerBinding.IsAllowed(
            "eleos-console", "other-subject", ["owner-subject"]));
        Assert.True(AgentOwnerBinding.IsAllowed(
            null, "other-subject", ["owner-subject"]));
        Assert.False(AgentOwnerBinding.IsBoundClient("eleos-console"));
        Assert.True(AgentOwnerBinding.IsBoundClient("dcr-abc"));
    }

    [Fact]
    public async Task UnknownClientRecovery_BeforeAuthentication_PaintsRealSession()
    {
        // Copilot PR #96: recovery runs before
        // UseAuthentication, so context.User starts anonymous;
        // the human page must still paint the real session by
        // authenticating the Identity cookie explicitly, and
        // the unknown agent gets the recovery page, not ID2052.
        var nextCalled = false;
        var middleware = new UnknownClientRecovery(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, "Arlex"),
                new Claim(ClaimTypes.Email, "arlex@example.org")
            ], "Identity.Application"));
        var context = UnknownClientContext(
            "text/html,application/xhtml+xml", principal);

        await middleware.InvokeAsync(context, UnknownApplications());

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status400BadRequest,
            context.Response.StatusCode);
        var body = ReadBody(context);
        Assert.Contains("Tu agente necesita registrarse otra vez", body);
        Assert.Contains("Arlex", body);
        Assert.Contains("arlex@example.org", body);
        Assert.DoesNotContain("Sin sesión", body);
    }

    [Fact]
    public async Task UnknownClientRecovery_AgentGetsInvalidClient_NotId2052()
    {
        var nextCalled = false;
        var middleware = new UnknownClientRecovery(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        var context = UnknownClientContext("application/json", null);

        await middleware.InvokeAsync(context, UnknownApplications());

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status400BadRequest,
            context.Response.StatusCode);
        var body = ReadBody(context);
        Assert.Contains("invalid_client", body);
        Assert.DoesNotContain("ID2052", body);
    }

    private static DefaultHttpContext UnknownClientContext(
        string accept, ClaimsPrincipal? principal)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAuthenticationService>(
            new StubAuthenticationService(principal));
        services.AddSingleton<IAntiforgery>(new StubAntiforgery());
        var context = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider()
        };
        context.Request.Path = "/connect/authorize";
        context.Request.QueryString =
            new QueryString("?client_id=agente-desconocido");
        context.Request.Headers.Accept = accept;
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static string ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return new StreamReader(
            context.Response.Body, Encoding.UTF8).ReadToEnd();
    }

    /// <summary>Application manager that knows no client: every
    /// lookup answers null, like a registration from another
    /// database.</summary>
    private static IOpenIddictApplicationManager UnknownApplications() =>
        DispatchProxy.Create<IOpenIddictApplicationManager,
            UnknownApplicationsProxy>();

    private class UnknownApplicationsProxy : DispatchProxy
    {
        protected override object? Invoke(
            MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.ReturnType == typeof(ValueTask<object?>)
                ? new ValueTask<object?>((object?)null)
                : throw new NotSupportedException(targetMethod.Name);
    }

    private sealed class StubAuthenticationService(
        ClaimsPrincipal? principal) : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(
            HttpContext context, string? scheme) =>
            Task.FromResult(principal is null
                ? AuthenticateResult.NoResult()
                : AuthenticateResult.Success(
                    new AuthenticationTicket(principal,
                        scheme ?? "Identity.Application")));

        public Task ChallengeAsync(
            HttpContext context, string? scheme,
            AuthenticationProperties? properties) =>
            throw new NotSupportedException();

        public Task ForbidAsync(
            HttpContext context, string? scheme,
            AuthenticationProperties? properties) =>
            throw new NotSupportedException();

        public Task SignInAsync(
            HttpContext context, string? scheme,
            ClaimsPrincipal principal,
            AuthenticationProperties? properties) =>
            throw new NotSupportedException();

        public Task SignOutAsync(
            HttpContext context, string? scheme,
            AuthenticationProperties? properties) =>
            throw new NotSupportedException();
    }

    private sealed class StubAntiforgery : IAntiforgery
    {
        public AntiforgeryTokenSet GetTokens(HttpContext httpContext) =>
            new("token-123", "cookie-123", "__RequestVerificationToken",
                "RequestVerificationToken");

        public AntiforgeryTokenSet GetAndStoreTokens(
            HttpContext httpContext) => GetTokens(httpContext);

        public Task<bool> IsRequestValidAsync(HttpContext httpContext) =>
            Task.FromResult(true);

        public Task ValidateRequestAsync(HttpContext httpContext) =>
            Task.CompletedTask;

        public void SetCookieTokenAndHeader(HttpContext httpContext)
        {
        }
    }
}
