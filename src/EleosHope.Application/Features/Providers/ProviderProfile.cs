using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Providers;

/// <summary>
/// The provider profile behind a publishing agent is derived from the
/// authenticated actor, never from an identifier the agent must guess
/// (real failure, 2026-12-29: a newly joined volunteer could not publish
/// food because publish_capacity demanded a providerId that no tool
/// exposed, and trying someone else's id answered "provider not found").
///
/// Rules: a volunteer always publishes as their own profile — a
/// providerId sent by the agent is ignored, so nobody can publish as
/// another provider. Only Eleos_Coordinador/Administrator may name a
/// provider explicitly (coordination work). Accounts registered before
/// the profile was created at registration are repaired here: the empty
/// profile is created on first publish or identity read, in the same
/// unit of work as the caller's change.
/// </summary>
public static class ProviderProfile
{
    public sealed record Resolved(Provider Provider, bool CreatedNow);

    /// <summary>Profile a publish command acts on (see class rules).</summary>
    public static async Task<Result<Resolved>> ResolveForPublishAsync(
        IProviderRepository providers,
        IActorRepository actors,
        ICurrentActor current,
        Guid? requestedProviderId,
        CancellationToken cancellationToken = default)
    {
        if (requestedProviderId is { } named
            && Authorization.IsEleosCoordinadorOrAdmin(current))
        {
            var namedProvider = await providers.GetByIdAsync(named, cancellationToken);
            return namedProvider is null
                ? Result.Failure<Resolved>(ApplicationErrors.NotFound("Provider"))
                : Result.Success(new Resolved(namedProvider, CreatedNow: false));
        }

        // Volunteer (or coordinator publishing their own): any providerId
        // the agent sent is ignored; the profile is the actor's own.
        var existing = await providers.GetByActorIdAsync(
            current.ActorId, cancellationToken);
        if (existing is not null)
            return Result.Success(new Resolved(existing, CreatedNow: false));
        var actor = await actors.GetByIdAsync(current.ActorId, cancellationToken);
        if (actor is null)
            return Result.Failure<Resolved>(
                ApplicationErrors.NotFound("Authenticated actor"));
        return await EnsureOwnAsync(providers, actor, cancellationToken);
    }

    /// <summary>The actor's own profile, created empty when missing.</summary>
    public static async Task<Result<Resolved>> EnsureOwnAsync(
        IProviderRepository providers,
        Actor actor,
        CancellationToken cancellationToken = default)
    {
        var existing = await providers.GetByActorIdAsync(actor.Id, cancellationToken);
        if (existing is not null)
            return Result.Success(new Resolved(existing, CreatedNow: false));

        var created = Provider.Register(
            actor.Id, ProviderKind.Person,
            string.IsNullOrWhiteSpace(actor.Organization)
                ? actor.DisplayName : actor.Organization);
        if (created.IsFailure)
            return Result.Failure<Resolved>(created.Error);
        await providers.AddAsync(created.Value, cancellationToken);
        return Result.Success(new Resolved(created.Value, CreatedNow: true));
    }
}
