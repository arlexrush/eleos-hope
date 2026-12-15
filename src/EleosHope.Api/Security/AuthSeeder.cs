using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Infrastructure.Persistence.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace EleosHope.Api.Security;

/// <summary>
/// Idempotent startup seeding: OAuth scopes (bound to the MCP resource),
/// public PKCE clients from configuration, and the bootstrap administrator
/// (only when no user exists and credentials are configured via secrets).
/// Dynamic Client Registration / Client ID Metadata Documents are not
/// implemented yet; agents use a configured client until then.
/// </summary>
public sealed class AuthSeeder(
    IServiceScopeFactory scopeFactory,
    IOptions<AuthSettings> settings,
    ILogger<AuthSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        var auth = settings.Value;

        var scopeManager = services.GetRequiredService<IOpenIddictScopeManager>();
        foreach (var name in RoleScopes.All)
        {
            if (await scopeManager.FindByNameAsync(name, cancellationToken) is null)
            {
                await scopeManager.CreateAsync(new OpenIddictScopeDescriptor
                {
                    Name = name,
                    DisplayName = name,
                    Resources = { auth.Resource }
                }, cancellationToken);
            }
        }

        var applicationManager = services.GetRequiredService<IOpenIddictApplicationManager>();
        foreach (var client in auth.Clients)
        {
            if (await applicationManager.FindByClientIdAsync(client.ClientId, cancellationToken) is not null)
                continue;

            var descriptor = new OpenIddictApplicationDescriptor
            {
                ClientId = client.ClientId,
                DisplayName = client.DisplayName,
                ClientType = ClientTypes.Public,
                ConsentType = ConsentTypes.Explicit,
                Permissions =
                {
                    Permissions.Endpoints.Authorization,
                    Permissions.Endpoints.Token,
                    Permissions.GrantTypes.AuthorizationCode,
                    Permissions.GrantTypes.RefreshToken,
                    Permissions.ResponseTypes.Code
                },
                Requirements = { Requirements.Features.ProofKeyForCodeExchange }
            };
            foreach (var scopeName in RoleScopes.All
                         .Append(global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.OpenId)
                         .Append(global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.Profile)
                         .Append(global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.OfflineAccess))
                descriptor.Permissions.Add(Permissions.Prefixes.Scope + scopeName);
            foreach (var uri in client.RedirectUris)
                descriptor.RedirectUris.Add(new Uri(uri));
            foreach (var uri in client.PostLogoutRedirectUris)
                descriptor.PostLogoutRedirectUris.Add(new Uri(uri));

            await applicationManager.CreateAsync(descriptor, cancellationToken);
            logger.LogInformation("Seeded OAuth client {ClientId}", client.ClientId);
        }

        await SeedBootstrapAdminAsync(services, auth, cancellationToken);
    }

    private async Task SeedBootstrapAdminAsync(
        IServiceProvider services, AuthSettings auth, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(auth.BootstrapAdminEmail)
            || string.IsNullOrWhiteSpace(auth.BootstrapAdminPassword))
            return;

        var authDb = services.GetRequiredService<AuthDbContext>();
        if (await authDb.Users.AnyAsync(cancellationToken))
            return;

        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = auth.BootstrapAdminEmail,
            Email = auth.BootstrapAdminEmail,
            DisplayName = "Administrator",
            EmailConfirmed = true
        };
        var created = await users.CreateAsync(user, auth.BootstrapAdminPassword);
        if (!created.Succeeded)
        {
            logger.LogWarning("Bootstrap admin not created: {Errors}",
                string.Join("; ", created.Errors.Select(e => e.Description)));
            return;
        }

        var actorResult = Actor.Register(user.Id.ToString(), user.DisplayName, ActorRole.Administrator);
        if (actorResult.IsFailure)
            return;
        var actor = actorResult.Value;
        actor.GrantMandate("personal-agent", RoleScopes.For(ActorRole.Administrator), DateTimeOffset.UtcNow);
        var actors = services.GetRequiredService<IActorRepository>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        await actors.AddAsync(actor, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded bootstrap administrator actor {ActorId}", actor.Id);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
