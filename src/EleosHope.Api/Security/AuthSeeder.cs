using EleosHope.Application.Abstractions;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Infrastructure.Persistence;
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
/// Agents register dynamically (RFC 7591); on startup every existing
/// client is repaired to carry the full Eleos scope set and the resource
/// permission, so clients registered by older builds keep working.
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
                    Permissions.ResponseTypes.Code,
                    Permissions.Prefixes.Resource + auth.Resource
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

        // Repair clients registered by older builds (missing scope/resource
        // permissions) instead of forcing people to re-register their agent.
        // Materialise first: updating while the list query streams on the
        // same connection fails with "A command is already in progress".
        var applications = new List<object>();
        await foreach (var application in applicationManager.ListAsync(cancellationToken: cancellationToken))
            applications.Add(application);
        // Evidence in the log of which database this Api serves:
        // a reauthorization failing with ID2052 while this count
        // is zero means the agent registered against another
        // instance/database or the data volume was reset.
        logger.LogInformation(
            "OAuth clients in this database: {Count}", applications.Count);
        foreach (var application in applications)
        {
            var descriptor = new OpenIddictApplicationDescriptor();
            await applicationManager.PopulateAsync(descriptor, application, cancellationToken);
            var before = descriptor.Permissions.Count;
            foreach (var scopeName in RoleScopes.All
                         .Append(global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.OpenId)
                         .Append(global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.Profile)
                         .Append(global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.OfflineAccess))
                descriptor.Permissions.Add(Permissions.Prefixes.Scope + scopeName);
            descriptor.Permissions.Add(Permissions.Prefixes.Resource + auth.Resource);
            if (descriptor.Permissions.Count != before)
            {
                await applicationManager.UpdateAsync(application, descriptor, cancellationToken);
                logger.LogInformation("Repaired OAuth client {ClientId} permissions", descriptor.ClientId);
            }
        }

        await SeedBootstrapAdminAsync(services, auth, cancellationToken);
    }

    private async Task SeedBootstrapAdminAsync(
        IServiceProvider services, AuthSettings auth, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(auth.BootstrapAdminEmail)
            || string.IsNullOrWhiteSpace(auth.BootstrapAdminPassword))
        {
            // Never skip silently: a missing bootstrap admin looks exactly
            // like a broken login, so say why no admin was seeded.
            logger.LogWarning(
                "Bootstrap admin not seeded: Auth__BootstrapAdminEmail and/or " +
                "Auth__BootstrapAdminPassword are not configured.");
            return;
        }

        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var existing = await users.FindByEmailAsync(auth.BootstrapAdminEmail);
        if (existing is not null)
        {
            // Repair a partial bootstrap from an earlier run (Identity user
            // created, domain actor/mandate missing) instead of skipping
            // forever because a user already exists.
            await EnsureBootstrapActorAsync(services, existing, cancellationToken);
            return;
        }

        var authDb = services.GetRequiredService<AuthDbContext>();
        if (await authDb.Users.AnyAsync(cancellationToken))
        {
            // Never create a second bootstrap admin over a live network.
            logger.LogInformation(
                "Bootstrap admin not seeded: users already exist and none matches {Email}.",
                auth.BootstrapAdminEmail);
            return;
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = auth.BootstrapAdminEmail,
            Email = auth.BootstrapAdminEmail,
            DisplayName = "Administrator",
            EmailConfirmed = true
        };

        // Same shared-connection transaction as registration: user + actor +
        // mandate commit together or not at all.
        var domainDb = services.GetRequiredService<EleosHopeDbContext>();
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
            var created = await users.CreateAsync(user, auth.BootstrapAdminPassword);
            if (!created.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                logger.LogWarning("Bootstrap admin not created: {Errors}",
                    string.Join("; ", created.Errors.Select(e => e.Description)));
                return;
            }
            await EnsureBootstrapActorAsync(services, user, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            logger.LogInformation("Bootstrap admin seeded: {Email}", auth.BootstrapAdminEmail);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogWarning(ex, "Bootstrap admin seeding failed; will retry on next start.");
        }
    }

    /// <summary>
    /// Creates the administrator domain actor (with mandate) when missing, or
    /// re-grants the mandate when the actor exists without an active one.
    /// Idempotent; safe to run on every start.
    /// </summary>
    private async Task EnsureBootstrapActorAsync(
        IServiceProvider services, ApplicationUser user, CancellationToken cancellationToken)
    {
        var actors = services.GetRequiredService<IActorRepository>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var actor = await actors.GetBySubjectIdAsync(user.Id.ToString(), cancellationToken);
        if (actor is null)
        {
            var actorResult = Actor.Register(user.Id.ToString(), user.DisplayName, ActorRole.Administrator);
            if (actorResult.IsFailure)
            {
                logger.LogWarning("Bootstrap actor not created: {Error}", actorResult.Error.Message);
                return;
            }
            actor = actorResult.Value;
            actor.GrantMandate("personal-agent", RoleScopes.For(ActorRole.Administrator), DateTimeOffset.UtcNow);
            await actors.AddAsync(actor, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Seeded/repaired bootstrap administrator actor {ActorId}", actor.Id);
        }
        else if (!actor.Mandates.Any(m => m.IsActive))
        {
            actor.GrantMandate("personal-agent", RoleScopes.For(ActorRole.Administrator), DateTimeOffset.UtcNow);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Repaired bootstrap administrator mandate for actor {ActorId}", actor.Id);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
