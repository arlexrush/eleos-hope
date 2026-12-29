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

    public sealed record LoginRequest(string Email, string Password);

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
            .RequireRateLimiting(ConsoleSession.RateLimitPolicy)
            .RequireCors(ConsoleSession.CorsPolicy);
        app.MapPost("/account/logout", LogoutAsync)
            .RequireCors(ConsoleSession.CorsPolicy);
        // In-console session (Arlex, 2026-12-29): identity + antiforgery
        // token for the console header and its login/register/logout
        // forms, without jumping to an external page.
        app.MapGet("/api/session", SessionAsync)
            .RequireCors(ConsoleSession.CorsPolicy);
    }

    private static async Task<IResult> SessionAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        IActorRepository actors,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var csrfToken = antiforgery.GetAndStoreTokens(context).RequestToken;
        if (context.User.Identity?.IsAuthenticated != true)
            return Results.Ok(new
            {
                authenticated = false,
                user = (object?)null,
                csrfToken,
                serverTime = clock.UtcNow
            });
        var subject = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var actor = subject is null
            ? null
            : await actors.GetBySubjectIdAsync(subject, cancellationToken);
        var nav = PageShell.SessionNav.FromUser(context.User);
        return Results.Ok(new
        {
            authenticated = true,
            user = new
            {
                displayName = actor?.DisplayName ?? nav.DisplayName,
                email = nav.Email,
                role = actor?.Role.ToPersistedName(),
                actorId = actor?.Id
            },
            csrfToken,
            serverTime = clock.UtcNow
        });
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
        // Cookie-clearing is state-changing in both shapes (browser form
        // and in-console JSON): antiforgery always required.
        if (!await antiforgery.IsRequestValidAsync(context))
            return Results.BadRequest(new { error = "antiforgery", message = "Vuelve a intentarlo desde la consola." });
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
            await foreach (var token in tokens.FindBySubjectAsync(user.Id.ToString(), cancellationToken))
                await tokens.TryRevokeAsync(token, cancellationToken);
            await foreach (var authorization in authorizations.FindBySubjectAsync(user.Id.ToString(), cancellationToken))
                await authorizations.TryRevokeAsync(authorization, cancellationToken);
        }
        await signIn.SignOutAsync();
        if (context.Request.HasFormContentType)
            return Results.Redirect(ReturnUrlPolicy.Sanitize(returnUrl));
        return Results.Ok(new { signedOut = true });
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
        var safeReturn = System.Net.WebUtility.HtmlEncode(ReturnUrlPolicy.Sanitize(returnUrl));
        var tokens = antiforgery.GetAndStoreTokens(context);
        // Already signed in: no dead-end card (Arlex, 2026-12-20) —
        // go straight to the requested return or the main page.
        if (context.User.Identity?.IsAuthenticated == true)
            return Results.Redirect(ReturnUrlPolicy.Sanitize(returnUrl));
        var body = $"""
            <section class="card">
              <div class="page-icon"><div class="icon sun"><svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="8" cy="14" r="4.5"/><path d="M11.5 10.5L20 2M16 6l3 3M13.5 8.5l2 2"/></svg></div></div>
              <h2 class="center">Entrar en Eleos Hope</h2>
              <form method="post" action="/account/login">
                <input type="hidden" name="__RequestVerificationToken" value="{tokens.RequestToken}" />
                <input type="hidden" name="returnUrl" value="{safeReturn}" />
                <label for="email">Correo</label>
                <input id="email" type="email" name="email" required autocomplete="email" />
                <label for="password">Contraseña</label>
                <input id="password" type="password" name="password" required autocomplete="current-password" />
                <div class="actions"><button type="submit">Entrar</button></div>
              </form>
              <p class="small muted">¿Aún no tienes cuenta?
              <a href="/account/join?returnUrl={safeReturn}">Unirme a Eleos Hope</a></p>
            </section>
            """;
        return Results.Content(
            PageShell.Wrap("Entrar", body, new PageShell.SessionNav(false)), "text/html; charset=utf-8");
    }

    private static async Task<IResult> LoginAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        SignInManager<ApplicationUser> signIn,
        CancellationToken cancellationToken)
    {
        string email, password;
        string? returnUrl = null;
        var isForm = context.Request.HasFormContentType;
        if (isForm)
        {
            // Browser form login is cookie-setting: require the antiforgery
            // token issued with the form (login CSRF protection).
            if (!await antiforgery.IsRequestValidAsync(context))
                return Results.BadRequest(new { error = "antiforgery", message = "Invalid antiforgery token." });
            var form = await context.Request.ReadFormAsync(cancellationToken);
            email = form["email"].ToString();
            password = form["password"].ToString();
            returnUrl = form["returnUrl"].ToString();
        }
        else
        {
            // In-console JSON login sets the session cookie too:
            // antiforgery token from GET /api/session, sent as the
            // RequestVerificationToken header. No token, no login.
            if (!await antiforgery.IsRequestValidAsync(context))
                return Results.BadRequest(new { error = "antiforgery", message = "Vuelve a intentarlo desde la consola." });
            var request = await context.Request.ReadFromJsonAsync<LoginRequest>(cancellationToken);
            if (request is null)
                return Results.BadRequest(new { error = "app.validation", message = ConsoleSession.InvalidCredentialsMessage });
            email = request.Email;
            password = request.Password;
            returnUrl = context.Request.Query["returnUrl"];
        }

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
        var safeReturn = ReturnUrlPolicy.Sanitize(returnUrl);
        if (isForm)
            return Results.Redirect(safeReturn);
        return Results.Ok(new { signedIn = true, returnUrl = safeReturn });
    }

    internal static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
