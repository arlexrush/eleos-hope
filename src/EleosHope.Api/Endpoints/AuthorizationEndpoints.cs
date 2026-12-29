using System.Net;
using System.Security.Claims;
using EleosHope.Api.Security;
using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Infrastructure.Persistence.Auth;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// OAuth 2.1 authorization + token endpoints (OpenIddict passthrough).
/// Explicit consent on every authorization; granted scopes are the
/// intersection of what the client asks and what the actor's active
/// mandate allows, so a token can never exceed the mandate. A
/// dynamically-registered personal agent is bound to its owner
/// (AgentOwnerBinding): it may only ever authenticate as the
/// account that first authorized it, never as another account.
/// </summary>
public static class AuthorizationEndpoints
{
    public static void MapAuthorizationEndpoints(this WebApplication app)
    {
        app.MapGet("/connect/authorize", AuthorizeGetAsync);
        app.MapPost("/connect/authorize", AuthorizePostAsync);
        app.MapPost("/connect/token", TokenAsync);

        // RFC 9728 protected resource metadata for MCP clients.
        app.MapGet("/.well-known/oauth-protected-resource", (
            IOptions<AuthSettings> settings) => Results.Ok(new
            {
                resource = settings.Value.Resource,
                authorization_servers = new[] { settings.Value.Issuer },
                scopes_supported = RoleScopes.All,
                bearer_methods_supported = new[] { "header" }
            })).RequireCors("mcp-inspector");
    }

    private static async Task<IResult> AuthorizeGetAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        UserManager<ApplicationUser> users,
        IActorRepository actors,
        IOpenIddictApplicationManager applications,
        IOpenIddictAuthorizationManager authorizations,
        IOpenIddictTokenManager tokenManager,
        CancellationToken cancellationToken)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("OpenIddict request not found.");

        var authenticate = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (!authenticate.Succeeded)
        {
            var returnUrl = context.Request.Path + context.Request.QueryString;
            return Results.Redirect($"/account/login?returnUrl={Uri.EscapeDataString(returnUrl)}");
        }

        var user = await users.GetUserAsync(authenticate.Principal);
        var actor = user is null
            ? null
            : await actors.GetBySubjectIdAsync(user.Id.ToString(), cancellationToken);
        if (user is null || actor is null)
            return Results.Forbid();

        // Agent-owner binding (Arlex, 2026-12-29): this agent may
        // only authenticate as its owner, the account that first
        // authorized it. A different web session gets no consent
        // form at all, and the owner's identity is not revealed.
        if (!await AgentOwnerBinding.IsAllowedAsync(
                request.ClientId, user.Id.ToString(),
                applications, authorizations, tokenManager, cancellationToken))
        {
            var boundTokens = antiforgery.GetAndStoreTokens(context);
            var boundBody = """
                <section class="card">
                  <h2 class="center">Este agente ya tiene dueño</h2>
                  <p class="center muted">Este agente solo puede
                  autenticarse en Eleos como su dueño, la cuenta que
                  lo autorizó. No puede autorizarse como otra
                  cuenta.</p>
                  <p class="center muted">Si quieres probar con otra
                  cuenta, esa persona necesita su propio agente; o
                  prueba con la oferta propia del dueño.</p>
                </section>
                """;
            return Results.Content(
                PageShell.Wrap("Agente amarrado a su dueño", boundBody,
                    new PageShell.SessionNav(true, boundTokens.RequestToken,
                        user.DisplayName, user.Email)),
                "text/html; charset=utf-8");
        }

        var tokens = antiforgery.GetAndStoreTokens(context);
        var hidden = string.Join("\n", context.Request.Query.Select(q =>
            $"<input type=\"hidden\" name=\"{WebUtility.HtmlEncode(q.Key)}\" value=\"{WebUtility.HtmlEncode(q.Value.ToString())}\" />"));
        var scopes = string.Join(", ", request.GetScopes().Select(WebUtility.HtmlEncode));

        var body = $"""
            <section class="card">
              <div class="page-icon"><div class="icon"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 20.5C7 16.5 3.5 13.3 3.5 9.6 3.5 7 5.5 5 8 5c1.7 0 3.2.9 4 2.3C12.8 5.9 14.3 5 16 5c2.5 0 4.5 2 4.5 4.6 0 3.7-3.5 6.9-8.5 10.9z"/></svg></div></div>
              <h2 class="center">Autorizar tu agente</h2>
              <p class="center muted">Ya estás dentro; solo falta
              autorizar a tu agente una vez. No tendrás que loguearte
              otra vez: la conexión queda persistente.</p>
              <p>{WebUtility.HtmlEncode(user.DisplayName)}
                 <span class="badge">{HomePage.RoleLabel(actor.Role.ToPersistedName())}</span></p>
              {(actor.IsApproved ? "" : "<p class=\"notice warn\"><strong>Tu cuenta está suspendida.</strong> " +
                  "Habla con Eleos Hope para reactivarla.</p>")}
              <p class="center">Tu agente <strong>{WebUtility.HtmlEncode(request.ClientId)}</strong>
                 pide estos permisos:</p>
              <p><code>{scopes}</code></p>
              <form method="post" action="/connect/authorize">
                {hidden}
                <input type="hidden" name="__RequestVerificationToken" value="{tokens.RequestToken}" />
                <div class="actions">
                  <button type="submit" name="decision" value="accept">Autorizar</button>
                  <button type="submit" name="decision" value="deny" class="ghost">Denegar</button>
                </div>
              </form>
              <p class="small muted center">Tu contraseña nunca pasa por el chat.
              Puedes revocar esto cuando quieras.</p>
            </section>
            """;
        var html = PageShell.Wrap("Autorizar agente", body, new PageShell.SessionNav(true, tokens.RequestToken, user.DisplayName, user.Email));
        return Results.Content(html, "text/html; charset=utf-8");
    }

    private static async Task<IResult> AuthorizePostAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        UserManager<ApplicationUser> users,
        IActorRepository actors,
        IOptions<AuthSettings> settings,
        IOpenIddictApplicationManager applications,
        IOpenIddictAuthorizationManager authorizations,
        IOpenIddictTokenManager tokenManager,
        CancellationToken cancellationToken)
    {
        if (!await antiforgery.IsRequestValidAsync(context))
            return Results.BadRequest(new { error = "antiforgery", message = "Invalid antiforgery token." });

        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("OpenIddict request not found.");

        var authenticate = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (!authenticate.Succeeded)
            return Results.Challenge(
                new AuthenticationProperties
                {
                    RedirectUri = context.Request.Path + context.Request.QueryString
                },
                [IdentityConstants.ApplicationScheme]);

        var form = await context.Request.ReadFormAsync(cancellationToken);
        if (form["decision"] != "accept")
        {
            return Results.Forbid(
                new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.AccessDenied,
                    [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] =
                        "The user denied the authorization request."
                }),
                [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        var user = await users.GetUserAsync(authenticate.Principal);
        var actor = user is null
            ? null
            : await actors.GetBySubjectIdAsync(user.Id.ToString(), cancellationToken);
        if (user is null || actor is null)
            return Results.Forbid();

        // Agent-owner binding, enforced again on consent: even a
        // hand-crafted POST cannot authorize this agent as a
        // different account while the owner's mandate is valid.
        if (!await AgentOwnerBinding.IsAllowedAsync(
                request.ClientId, user.Id.ToString(),
                applications, authorizations, tokenManager, cancellationToken))
        {
            return Results.Forbid(
                new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.AccessDenied,
                    [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] =
                        "This agent is bound to its owner and cannot be authorized as another account."
                }),
                [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        // RFC 8707: when the client names a resource, it must be our MCP endpoint.
        var resources = request.GetResources();
        if (resources.Length > 0 && !resources.Contains(settings.Value.Resource))
        {
            return Results.Forbid(
                new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidTarget,
                    [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] =
                        "Unknown resource indicator."
                }),
                [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        // Granted = requested ∩ mandate. openid/profile/offline_access always pass.
        var granted = ScopePolicy.IntersectWithMandate(
            request.GetScopes(),
            actor.Mandates.Where(m => m.IsActive).SelectMany(m => m.Scopes));
        if (!granted.Any(s => RoleScopes.All.Contains(s)))
        {
            return Results.Forbid(
                new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidScope,
                    [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] =
                        "None of the requested scopes is allowed by the actor's mandate."
                }),
                [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        var identity = new ClaimsIdentity(
            authenticationType: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme,
            nameType: Claims.Name,
            roleType: EleosClaims.Role);
        identity.AddClaim(new Claim(Claims.Subject, user.Id.ToString()));
        identity.AddClaim(new Claim(EleosClaims.ActorId, actor.Id.ToString()));
        identity.AddClaim(new Claim(EleosClaims.Role, actor.Role.ToPersistedName()));
        identity.AddClaim(new Claim(Claims.Name, user.DisplayName));
        if (user.Email is not null)
            identity.AddClaim(new Claim(Claims.Email, user.Email));

        var principal = new ClaimsPrincipal(identity);
        principal.SetScopes(granted);
        principal.SetResources(settings.Value.Resource);
        foreach (var claim in identity.Claims)
        {
            claim.SetDestinations(claim.Type switch
            {
                Claims.Subject or Claims.Name or Claims.Email =>
                    [Destinations.AccessToken, Destinations.IdentityToken],
                _ => [Destinations.AccessToken]
            });
        }

        return Results.SignIn(principal, null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static async Task<IResult> TokenAsync(
        HttpContext context,
        IActorRepository actors,
        CancellationToken cancellationToken)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("OpenIddict request not found.");

        if (!request.IsAuthorizationCodeGrantType() && !request.IsRefreshTokenGrantType())
            throw new NotSupportedException("Only authorization_code and refresh_token grants are supported.");

        var authenticate = await context.AuthenticateAsync(
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        if (!authenticate.Succeeded || authenticate.Principal is null)
        {
            return Results.Forbid(
                new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
                    [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] =
                        "The authorization code or refresh token is no longer valid."
                }),
                [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        // Revocation by actor: a deleted actor or fully revoked mandate stops refresh.
        var subject = authenticate.Principal.FindFirstValue(Claims.Subject);
        var actor = subject is null
            ? null
            : await actors.GetBySubjectIdAsync(subject, cancellationToken);
        if (actor is null || !actor.Mandates.Any(m => m.IsActive))
        {
            return Results.Forbid(
                new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
                    [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] =
                        "The actor or its mandate has been revoked."
                }),
                [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        // Revalidate scopes against the CURRENT active mandate on every
        // redemption (authorization code and refresh alike): scopes removed
        // from the mandate since the grant must not survive into the new
        // access token. The role claim is refreshed from the actor too.
        var principal = authenticate.Principal;
        var granted = ScopePolicy.IntersectWithMandate(
            principal.GetScopes(),
            actor.Mandates.Where(m => m.IsActive).SelectMany(m => m.Scopes));
        if (!granted.Any(s => RoleScopes.All.Contains(s)))
        {
            return Results.Forbid(
                new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidScope,
                    [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] =
                        "None of the granted scopes is allowed by the actor's current mandate."
                }),
                [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }
        principal.SetScopes(granted);
        if (principal.Identity is ClaimsIdentity identity)
        {
            foreach (var stale in identity.FindAll(EleosClaims.Role).ToList())
                identity.RemoveClaim(stale);
            var roleClaim = new Claim(EleosClaims.Role, actor.Role.ToPersistedName());
            roleClaim.SetDestinations(Destinations.AccessToken);
            identity.AddClaim(roleClaim);
        }

        // OpenIddict rotates the refresh token on every redemption.
        return Results.SignIn(
            principal, null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }
}
