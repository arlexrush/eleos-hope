using System.Security.Cryptography;
using System.Text;
using EleosHope.Api.Security;
using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Infrastructure.Persistence.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Validation.AspNetCore;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Invitation-only registration and cookie login for the authorize flow.
/// The role/organization/zone of a new actor come from the invitation,
/// never from the request body.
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
        // Coordinator/admin only: scope policy + role claim checked in handler.
        app.MapPost("/api/invitations", CreateInvitationAsync)
            .RequireAuthorization(new Microsoft.AspNetCore.Authorization.AuthorizeAttribute
            {
                AuthenticationSchemes = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme,
                Policy = "scope:" + Scopes.CoordinationManage
            });

        app.MapPost("/account/register", RegisterAsync);
        app.MapGet("/account/login", LoginForm);
        app.MapPost("/account/login", LoginAsync);
        app.MapPost("/account/logout", async (SignInManager<ApplicationUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.Ok(new { signedOut = true });
        });
    }

    private static async Task<IResult> CreateInvitationAsync(
        CreateInvitationRequest request,
        AuthDbContext authDb,
        ICurrentActor current,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (current.Role is not (ActorRole.Coordinator or ActorRole.Administrator))
            return Results.Forbid();
        if (!Enum.TryParse<ActorRole>(request.Role, ignoreCase: true, out var role))
            return Results.BadRequest(new { error = "app.validation", message = $"Unknown role '{request.Role}'." });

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
            role = role.ToString(),
            invitation.ExpiresAt
        });
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        AuthDbContext authDb,
        UserManager<ApplicationUser> users,
        IActorRepository actors,
        IUnitOfWork unitOfWork,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var hash = Hash(request.InvitationToken);
        var invitation = await authDb.Invitations
            .FirstOrDefaultAsync(i => i.TokenHash == hash, cancellationToken);
        if (invitation is null || !invitation.IsUsable(now))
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
        var created = await users.CreateAsync(user, request.Password);
        if (!created.Succeeded)
            return Results.BadRequest(new
            {
                error = "identity.create",
                message = string.Join("; ", created.Errors.Select(e => e.Description))
            });

        // Domain actor linked by SubjectId, with a mandate for the personal agent.
        // Two DbContexts share one database but not one transaction: on failure
        // the Identity user is removed again (documented, acceptable for pilot).
        var actorResult = Actor.Register(
            user.Id.ToString(), user.DisplayName, invitation.Role,
            invitation.Organization, invitation.Zone);
        if (actorResult.IsFailure)
        {
            await users.DeleteAsync(user);
            return Results.BadRequest(new { error = actorResult.Error.Code, message = actorResult.Error.Message });
        }
        var actor = actorResult.Value;
        var mandate = actor.GrantMandate("personal-agent", RoleScopes.For(invitation.Role), now);
        if (mandate.IsFailure)
        {
            await users.DeleteAsync(user);
            return Results.BadRequest(new { error = mandate.Error.Code, message = mandate.Error.Message });
        }

        await actors.AddAsync(actor, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        invitation.UsedAt = now;
        invitation.UsedByUserId = user.Id;
        await authDb.SaveChangesAsync(cancellationToken);

        return Results.Created($"/account/{user.Id}", new
        {
            userId = user.Id,
            actorId = actor.Id,
            role = invitation.Role.ToString(),
            scopes = RoleScopes.For(invitation.Role)
        });
    }

    private static IResult LoginForm(string? returnUrl)
    {
        var safeReturn = System.Net.WebUtility.HtmlEncode(
            returnUrl is not null && returnUrl.StartsWith('/') ? returnUrl : "/");
        var html = $"""
            <!DOCTYPE html>
            <html lang="es"><head><meta charset="utf-8"><title>Eleos Hope</title></head>
            <body>
              <h1>Entrar en Eleos Hope</h1>
              <form method="post" action="/account/login">
                <input type="hidden" name="returnUrl" value="{safeReturn}" />
                <label>Correo <input type="email" name="email" required /></label>
                <label>Contraseña <input type="password" name="password" required /></label>
                <button type="submit">Entrar</button>
              </form>
            </body></html>
            """;
        return Results.Content(html, "text/html; charset=utf-8");
    }

    private static async Task<IResult> LoginAsync(
        HttpContext context,
        SignInManager<ApplicationUser> signIn,
        CancellationToken cancellationToken)
    {
        string email, password;
        string? returnUrl = null;
        var isForm = context.Request.HasFormContentType;
        if (isForm)
        {
            var form = await context.Request.ReadFormAsync(cancellationToken);
            email = form["email"].ToString();
            password = form["password"].ToString();
            returnUrl = form["returnUrl"].ToString();
        }
        else
        {
            var request = await context.Request.ReadFromJsonAsync<LoginRequest>(cancellationToken);
            if (request is null)
                return Results.BadRequest();
            email = request.Email;
            password = request.Password;
            returnUrl = context.Request.Query["returnUrl"];
        }

        var result = await signIn.PasswordSignInAsync(
            email.Trim(), password, isPersistent: false, lockoutOnFailure: true);
        if (!result.Succeeded)
            return Results.Unauthorized();
        if (isForm && returnUrl is not null && returnUrl.StartsWith('/'))
            return Results.Redirect(returnUrl);
        return Results.Ok(new { signedIn = true, returnUrl });
    }

    internal static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
