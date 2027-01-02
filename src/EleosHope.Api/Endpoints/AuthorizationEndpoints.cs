using System.Net;
using System.Security.Claims;
using System.Text.Json;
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
            return Results.Content(
                BuildBoundAgentPage(
                    user.DisplayName, user.Email,
                    boundTokens.RequestToken ?? ""),
                "text/html; charset=utf-8");
        }

        var tokens = antiforgery.GetAndStoreTokens(context);
        var fields = context.Request.Query
            .Select(q => new KeyValuePair<string, string>(
                q.Key, q.Value.ToString()))
            .ToList();
        var scopes = string.Join(", ", request.GetScopes());
        return Results.Content(
            BuildConsentPage(
                user.DisplayName, user.Email,
                actor.Role.ToPersistedName(), actor.IsApproved,
                request.ClientId ?? "", scopes, fields,
                tokens.RequestToken ?? ""),
            "text/html; charset=utf-8");
    }

    /// <summary>
    /// Agent bound to its owner, in Blazor (v4.18): a different
    /// web session gets no consent form at all and the owner's
    /// identity is not revealed — only this notice, with the
    /// signed-in person's own session block in the fallback.
    /// </summary>
    public static string BuildBoundAgentPage(
        string? displayName, string? email, string antiforgeryToken)
    {
        var initial = $"""
            {BlazorHost.SessionFallback(true, displayName, email, antiforgeryToken)}
            <h1>Este agente ya tiene dueño</h1>
            <p>Este agente solo puede autenticarse en Eleos como
            su dueño, la cuenta que lo autorizó. No puede
            autorizarse como otra cuenta.</p>
            <p>Si quieres probar con otra cuenta, esa persona
            necesita su propio agente; o prueba con la oferta
            propia del dueño.</p>
            <p role="status">Cargando la página de Eleos…</p>
            """;
        return BlazorHost.Build(
            "Agente amarrado a su dueño", "agente-dueno", true,
            displayName, BlazorHost.PublicEmail(email),
            antiforgeryToken, initial);
    }

    /// <summary>
    /// OAuth consent in Blazor (v4.18, Arlex 2027-01-02), same
    /// contract as the hand-written page: explicit consent on
    /// every authorization, identity bound to the mandate
    /// owner, granted scopes the intersection the server
    /// computes on POST. The server paints the confirmed facts
    /// —who, role, suspended or not, client, requested scopes
    /// and every authorize-request field— into the host meta;
    /// the component renders the real form posting to
    /// /connect/authorize with those fields as hidden inputs,
    /// the antiforgery token and the person's own accept/deny
    /// decision. The host fallback carries that same real
    /// form, so consenting works even if WebAssembly never
    /// starts.
    /// </summary>
    public static string BuildConsentPage(
        string? displayName, string? email, string role,
        bool isApproved, string clientId, string scopes,
        IReadOnlyList<KeyValuePair<string, string>> fields,
        string antiforgeryToken)
    {
        var hidden = string.Join("\n", fields.Select(f =>
            $"<input type=\"hidden\" name=\"{WebUtility.HtmlEncode(f.Key)}\" value=\"{WebUtility.HtmlEncode(f.Value)}\" />"));
        var initial = $"""
            {BlazorHost.SessionFallback(true, displayName, email, antiforgeryToken)}
            <h1>Autorizar tu agente</h1>
            <p>Ya estás dentro; solo falta autorizar a tu agente
            una vez. No tendrás que loguearte otra vez: la
            conexión queda persistente.</p>
            <p>{WebUtility.HtmlEncode(displayName)}
               <span>{HomePage.RoleLabel(role)}</span></p>
            {(isApproved ? "" : "<p><strong>Tu cuenta está suspendida.</strong> " +
                "Habla con Eleos Hope para reactivarla.</p>")}
            <p>Tu agente <strong>{WebUtility.HtmlEncode(clientId)}</strong>
               pide estos permisos:</p>
            <p><code>{WebUtility.HtmlEncode(scopes)}</code></p>
            <form method="post" action="/connect/authorize">
              {hidden}
              <input type="hidden" name="__RequestVerificationToken" value="{WebUtility.HtmlEncode(antiforgeryToken)}" />
              <p><button type="submit" name="decision" value="accept">Autorizar</button>
              <button type="submit" name="decision" value="deny">Denegar</button></p>
            </form>
            <p>Tu contraseña nunca pasa por el chat. Puedes
            revocar esto cuando quieras.</p>
            <p role="status">Cargando la página de Eleos…</p>
            """;
        return BlazorHost.Build(
            "Autorizar agente", "autorizar", true,
            displayName, BlazorHost.PublicEmail(email),
            antiforgeryToken, initial,
            new Dictionary<string, string?>
            {
                ["eleos-role"] = role,
                ["eleos-client-id"] = clientId,
                ["eleos-scopes"] = scopes,
                ["eleos-suspended"] = isApproved ? "0" : "1",
                ["eleos-authorize-fields"] = JsonSerializer.Serialize(
                    fields.Select(f => new[] { f.Key, f.Value }))
            });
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
