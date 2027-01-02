using System.Security.Cryptography;
using System.Text;
using EleosHope.Api.Security;
using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Infrastructure.Persistence;
using EleosHope.Infrastructure.Persistence.Auth;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using System.Security.Claims;
using OpenIddict.Validation.AspNetCore;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Invitation-only registration and cookie login for the authorize flow.
/// The role/organization/zone of a new actor come from the invitation,
/// never from the request body. Volunteer invitations carry both
/// attributes (monitor and provider); Eleos_Coordinador (the coordinating
/// software itself) and Administrator (the owner's bootstrap key) are
/// separate privileged roles an invitation may grant explicitly.
/// </summary>
public static class AccountEndpoints
{
    public sealed record CreateInvitationRequest(
        string Role, string? Email = null, string? Organization = null,
        string? Zone = null, int ValidDays = 7);

    public sealed record RegisterRequest(
        string InvitationToken, string Email, string Password, string DisplayName);


    public static void MapAccountEndpoints(this WebApplication app)
    {
        // Eleos_Coordinador/admin only: scope policy + role claim checked in handler.
        app.MapPost("/api/invitations", CreateInvitationAsync)
            .RequireAuthorization(new Microsoft.AspNetCore.Authorization.AuthorizeAttribute
            {
                AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme,
                Policy = "scope:" + Scopes.CoordinationManage
            });

        app.MapPost("/account/register", RegisterAsync)
            .RequireRateLimiting(ConsoleSession.RateLimitPolicy);
        app.MapGet("/account/login", LoginForm);
        app.MapPost("/account/login", LoginAsync)
            .RequireRateLimiting(ConsoleSession.RateLimitPolicy);
        app.MapPost("/account/logout", LogoutAsync);
        // No /api/session and no JSON login (Arlex, 2026-12-29):
        // console identity is the agent owner bound to the OAuth
        // mandate, read via MCP get_my_identity. Nobody logs in
        // with a password inside someone else's console.
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        SignInManager<ApplicationUser> signIn,
        UserManager<ApplicationUser> users,
        IOpenIddictTokenManager tokens,
        IOpenIddictAuthorizationManager authorizations,
        CancellationToken cancellationToken)
    {
        // Cookie-clearing is state-changing: antiforgery always required.
        if (!await antiforgery.IsRequestValidAsync(context))
            return Results.BadRequest(new { error = "antiforgery", message = "Vuelve a intentarlo desde la página de Eleos." });
        string? returnUrl = null;
        if (context.Request.HasFormContentType)
        {
            var form = await context.Request.ReadFormAsync(cancellationToken);
            returnUrl = form["returnUrl"].ToString();
        }
        // Invalidate, not just clear: rotate the security stamp (other
        // cookies die) and revoke the person's OAuth tokens and
        // authorizations, so agent refresh tokens stop working too.
        var user = await users.GetUserAsync(context.User);
        if (user is not null)
        {
            await users.UpdateSecurityStampAsync(user);
            await RevokeSubjectGrantsAsync(
                tokens, authorizations, user.Id.ToString(), cancellationToken);
        }
        await signIn.SignOutAsync();
        return Results.Redirect(ReturnUrlPolicy.Sanitize(returnUrl));
    }

    /// <summary>
    /// Revokes only this person's grants (tokens + authorizations found
    /// by subject). It never deletes the OAuth application: the agent's
    /// dynamically-registered client_id must survive logout. Revoking
    /// is also what expressly releases the agent-owner binding
    /// (AgentOwnerBinding): while the owner's grants are valid, that
    /// agent cannot be authorized as another account. Other accounts'
    /// mandates are untouched because every lookup is scoped to this
    /// subject. Revoking a mandate is not deleting the client
    /// (Arlex, 2026-12-29, ID2052 incident).
    /// </summary>
    internal static async Task RevokeSubjectGrantsAsync(
        IOpenIddictTokenManager tokens,
        IOpenIddictAuthorizationManager authorizations,
        string subjectId,
        CancellationToken cancellationToken)
    {
        await foreach (var token in tokens.FindBySubjectAsync(subjectId, cancellationToken))
            await tokens.TryRevokeAsync(token, cancellationToken);
        await foreach (var authorization in authorizations.FindBySubjectAsync(subjectId, cancellationToken))
            await authorizations.TryRevokeAsync(authorization, cancellationToken);
    }

    private static async Task<IResult> CreateInvitationAsync(
        CreateInvitationRequest request,
        AuthDbContext authDb,
        ICurrentActor current,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (!current.Role.IsEleosCoordinadorOrAdministrator())
            return Results.Forbid();
        if (!ActorRoleExtensions.TryParse(request.Role, out var requestedRole))
            return Results.BadRequest(new { error = "app.validation", message = $"Unknown role '{request.Role}'." });
        // Legacy invitations naming Monitor or Provider alone now mean
        // the double volunteer attribute; privileged roles stay distinct.
        var role = requestedRole.Normalize();

        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var now = clock.UtcNow;
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            TokenHash = Hash(token),
            Email = request.Email?.Trim().ToLowerInvariant(),
            Role = role,
            Organization = request.Organization,
            Zone = request.Zone,
            CreatedByActorId = current.ActorId,
            CreatedAt = now,
            ExpiresAt = now.AddDays(Math.Clamp(request.ValidDays, 1, 30))
        };
        authDb.Invitations.Add(invitation);
        await authDb.SaveChangesAsync(cancellationToken);

        // The plain token is returned exactly once; only its hash is stored.
        return Results.Created($"/api/invitations/{invitation.Id}", new
        {
            invitation.Id,
            token,
            role = role.ToPersistedName(),
            invitation.ExpiresAt
        });
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        AuthDbContext authDb,
        EleosHopeDbContext domainDb,
        UserManager<ApplicationUser> users,
        IActorRepository actors,
        IProviderRepository providers,
        IUnitOfWork unitOfWork,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var hash = Hash(request.InvitationToken);
        var invitation = await authDb.Invitations
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.TokenHash == hash, cancellationToken);
        if (invitation is null || !invitation.IsUsable(now)
            || !invitation.Role.IsValidRole())
            return Results.BadRequest(new { error = "invitation.invalid", message = "Invitation is invalid, used or expired." });
        if (invitation.Email is not null
            && !string.Equals(invitation.Email, request.Email.Trim(), StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest(new { error = "invitation.email", message = "This invitation is for a different email." });

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            DisplayName = request.DisplayName.Trim(),
            EmailConfirmed = true // invitation proves the channel; no open registration
        };

        // Atomic registration: both DbContexts share one PostgreSQL database,
        // so they also share one connection and one transaction. The
        // invitation is claimed with a conditional update (still unused and
        // unexpired) inside that transaction: a concurrent registration with
        // the same token updates zero rows and is rejected, and any later
        // failure rolls everything back - no partial account, no consumed
        // invitation, no orphan actor/provider.
        var connection = authDb.Database.GetDbConnection();
        // Both contexts must use the SAME connection instance, otherwise EF
        // rejects enlisting the second context in the transaction.
        domainDb.Database.SetDbConnection(connection);
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await authDb.Database.UseTransactionAsync(transaction, cancellationToken);
        await domainDb.Database.UseTransactionAsync(transaction, cancellationToken);
        try
        {
            var claimed = await authDb.Invitations
                .Where(i => i.TokenHash == hash && i.UsedAt == null && i.ExpiresAt > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(i => i.UsedAt, now)
                    .SetProperty(i => i.UsedByUserId, user.Id), cancellationToken);
            if (claimed != 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new { error = "invitation.invalid", message = "Invitation is invalid, used or expired." });
            }

            var created = await users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new
                {
                    error = "identity.create",
                    message = string.Join("; ", created.Errors.Select(e => e.Description))
                });
            }

            // Domain actor linked by SubjectId, with a mandate for the personal agent.
            var actorResult = Actor.Register(
                user.Id.ToString(), user.DisplayName, invitation.Role,
                invitation.Organization, invitation.Zone);
            if (actorResult.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new { error = actorResult.Error.Code, message = actorResult.Error.Message });
            }
            var actor = actorResult.Value;
            var mandate = actor.GrantMandate("personal-agent", RoleScopes.For(actor.Role), now);
            if (mandate.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Results.BadRequest(new { error = mandate.Error.Code, message = mandate.Error.Message });
            }
            await actors.AddAsync(actor, cancellationToken);

            // Provider profile at onboarding for every volunteer (both
            // attributes by default, empty until they publish) and for
            // coordinators, so publish_capacity/publish_transport work
            // from day one with no extra step.
            Guid? providerId = null;
            if (actor.Role.IsVolunteer() || actor.Role.Has(ActorRole.EleosCoordinador))
            {
                var providerResult = Provider.Register(
                    actor.Id, ProviderKind.Person,
                    string.IsNullOrWhiteSpace(invitation.Organization)
                        ? user.DisplayName
                        : invitation.Organization);
                if (providerResult.IsFailure)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return Results.BadRequest(new { error = providerResult.Error.Code, message = providerResult.Error.Message });
                }
                providerId = providerResult.Value.Id;
                await providers.AddAsync(providerResult.Value, cancellationToken);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Results.Created($"/account/{user.Id}", new
            {
                userId = user.Id,
                actorId = actor.Id,
                providerId,
                role = actor.Role.ToPersistedName(),
                scopes = RoleScopes.For(actor.Role)
            });
        }
        catch (DbUpdateException)
        {
            // E.g. a concurrent registration with the same email hitting the
            // unique index: roll back so the invitation stays usable.
            await transaction.RollbackAsync(cancellationToken);
            return Results.BadRequest(new
            {
                error = "identity.create",
                message = "The account could not be created (email may already be registered)."
            });
        }
    }

    private static IResult LoginForm(HttpContext context, IAntiforgery antiforgery, string? returnUrl)
    {
        var tokens = antiforgery.GetAndStoreTokens(context);
        // Already signed in: no dead-end card (Arlex, 2026-12-20) —
        // go straight to the requested return or the main page.
        if (context.User.Identity?.IsAuthenticated == true)
            return Results.Redirect(ReturnUrlPolicy.Sanitize(returnUrl));
        return Results.Content(
            BuildLoginPage(tokens.RequestToken ?? "",
                ReturnUrlPolicy.Sanitize(returnUrl)),
            "text/html; charset=utf-8");
    }

    /// <summary>
    /// Legacy/Administrator login in Blazor (v4.18, Arlex
    /// 2027-01-02), same contract as the hand-written page:
    /// the web form for accounts that have a password (the
    /// owner's Administrator key, legacy invited accounts),
    /// posting to /account/login with antiforgery and the
    /// sanitized return URL. Not a volunteer login and never
    /// a way into someone else's console — console identity
    /// stays bound to the agent owner's mandate. The host
    /// fallback carries that same real form, so entering
    /// works even if WebAssembly never starts; the bridge
    /// captures only the email and the focused field from it,
    /// never the password.
    /// </summary>
    public static string BuildLoginPage(
        string antiforgeryToken, string safeReturnUrl)
    {
        var token = System.Net.WebUtility.HtmlEncode(antiforgeryToken);
        var safeReturn = System.Net.WebUtility.HtmlEncode(safeReturnUrl);
        var initial = $"""
            {BlazorHost.SessionFallback(false, null, null, null)}
            <h1>Entrar en Eleos Hope</h1>
            <form id="eleos-login-fallback-form" method="post" action="/account/login">
              <input type="hidden" name="__RequestVerificationToken" value="{token}" />
              <input type="hidden" name="returnUrl" value="{safeReturn}" />
              <p><label for="email">Correo</label><br>
              <input id="email" type="email" name="email" required autocomplete="email" /></p>
              <p><label for="password">Contraseña</label><br>
              <input id="password" type="password" name="password" required autocomplete="current-password" /></p>
              <p><button type="submit">Entrar</button></p>
            </form>
            <p>¿Aún no tienes cuenta?
            <a href="/account/join?returnUrl={safeReturn}">Unirme a Eleos Hope</a></p>
            <p role="status">Cargando la página de Eleos…</p>
            """;
        return BlazorHost.Build(
            "Entrar", "entrar", false, null, null,
            antiforgeryToken, initial,
            new Dictionary<string, string?>
            {
                ["eleos-return-url"] = safeReturnUrl
            });
    }

    private static async Task<IResult> LoginAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        SignInManager<ApplicationUser> signIn,
        CancellationToken cancellationToken)
    {
        // Web form only, same-site on the auth host. The console
        // never collects a password: its identity is the agent
        // owner bound to the OAuth mandate (Arlex, 2026-12-29),
        // so a JSON login from a console origin is refused.
        if (!context.Request.HasFormContentType)
            return Results.BadRequest(new { error = "app.validation", message = ConsoleSession.InvalidCredentialsMessage });
        // Browser form login is cookie-setting: require the antiforgery
        // token issued with the form (login CSRF protection).
        if (!await antiforgery.IsRequestValidAsync(context))
            return Results.BadRequest(new { error = "antiforgery", message = "Invalid antiforgery token." });
        var form = await context.Request.ReadFormAsync(cancellationToken);
        var email = form["email"].ToString();
        var password = form["password"].ToString();
        var returnUrl = form["returnUrl"].ToString();

        var validation = ConsoleSession.ValidateCredentials(email, password);
        if (validation is not null)
            return Results.BadRequest(new { error = "app.validation", message = validation });

        var result = await signIn.PasswordSignInAsync(
            email.Trim(), password, isPersistent: true, lockoutOnFailure: true);
        if (!result.Succeeded)
            // Generic on purpose: never reveal whether the account
            // exists, is locked or the password was wrong.
            return Results.Json(
                new { error = "auth.invalid", message = ConsoleSession.InvalidCredentialsMessage },
                statusCode: StatusCodes.Status401Unauthorized);
        return Results.Redirect(ReturnUrlPolicy.Sanitize(returnUrl));
    }

    internal static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
