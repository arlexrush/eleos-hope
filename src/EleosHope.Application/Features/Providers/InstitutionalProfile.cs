using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Features.Providers;

/// <summary>
/// Institutional profile (ontology Slice 4, Arlex 2027-01-01):
/// official actors — emergency, health, fire, civil protection and
/// the social services of each locality — are members of the network
/// by territory and geographic competence. An organisation declares
/// its profile through its own agent; the declaration is a claim
/// that stays pending, receiving nothing of the emergency layer,
/// until Eleos_Coordinador/Administrator verifies it. Nobody
/// self-assigns official competence, and Eleos hands out no phone
/// numbers: the verified actor receives the incident inside Eleos.
/// </summary>
public sealed record InstitutionalProfileView(
    Guid ProviderId,
    string DisplayName,
    OfficialServiceKind? OfficialServiceKind,
    InstitutionalVerificationStatus Status,
    string? TerritoryCountry,
    string? TerritoryRegion,
    string? TerritoryLocality,
    string? TerritoryPostalCode,
    IReadOnlyList<IncidentLayer> DeclaredAttendingLayers,
    IReadOnlyList<IncidentLayer> EffectiveAttendingLayers,
    string HumanState);

public static class InstitutionalProfileViews
{
    public static InstitutionalProfileView Of(Provider provider) => new(
        provider.Id,
        provider.DisplayName,
        provider.OfficialKind,
        provider.InstitutionalStatus,
        provider.Territory.Country,
        provider.Territory.Region,
        provider.Territory.Locality,
        provider.Territory.PostalCode,
        provider.AttendingLayers,
        provider.EffectiveAttendingLayers,
        provider.InstitutionalStatus switch
        {
            InstitutionalVerificationStatus.Verified =>
                "Perfil institucional verificado: recibe incidencias de " +
                "su capa y su territorio dentro de Eleos.",
            InstitutionalVerificationStatus.PendingVerification =>
                "Perfil institucional declarado, pendiente de " +
                "verificación: todavía no recibe incidencias de las " +
                "capas de emergencia ni catástrofe.",
            InstitutionalVerificationStatus.Rejected =>
                "Perfil institucional no verificado: atiende solo " +
                "como actor comunitario en sus capas declaradas.",
            _ => "Sin perfil institucional: actor comunitario de las " +
                "capas individuo y familia."
        });
}

public sealed record DeclareInstitutionalProfileCommand(
    OfficialServiceKind OfficialServiceKind,
    string? TerritoryCountry,
    string? TerritoryRegion,
    string? TerritoryLocality,
    string? TerritoryPostalCode,
    IReadOnlyList<IncidentLayer> AttendingLayers);

public sealed class DeclareInstitutionalProfileHandler(
    IProviderRepository providers,
    IActorRepository actors,
    IUnitOfWork unitOfWork,
    ICurrentActor current)
{
    public async Task<Result<InstitutionalProfileView>> HandleAsync(
        DeclareInstitutionalProfileCommand command,
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CapacityPublish,
            ActorRole.Provider, ActorRole.Monitor, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<InstitutionalProfileView>(authorized.Error);

        var territory = Territory.Create(
            command.TerritoryCountry, command.TerritoryRegion,
            command.TerritoryLocality, command.TerritoryPostalCode);
        if (territory.IsFailure)
            return Result.Failure<InstitutionalProfileView>(territory.Error);

        // Own profile only, derived from the authenticated actor:
        // nobody declares an institution in someone else's name.
        var resolved = await ProviderProfile.ResolveForPublishAsync(
            providers, actors, current, requestedProviderId: null, cancellationToken);
        if (resolved.IsFailure)
            return Result.Failure<InstitutionalProfileView>(resolved.Error);
        var provider = resolved.Value.Provider;

        var declared = provider.DeclareInstitutionalProfile(
            command.OfficialServiceKind, territory.Value, command.AttendingLayers);
        if (declared.IsFailure)
            return Result.Failure<InstitutionalProfileView>(declared.Error);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(InstitutionalProfileViews.Of(provider));
    }
}

public sealed record VerifyInstitutionalProfileCommand(
    Guid ProviderId,
    bool Approve,
    string? Note = null);

public sealed class VerifyInstitutionalProfileHandler(
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<InstitutionalProfileView>> HandleAsync(
        VerifyInstitutionalProfileCommand command,
        CancellationToken cancellationToken = default)
    {
        // Verification is coordination work: Eleos_Coordinador (the
        // software, through the owner's mandate) or Administrator.
        var authorized = Authorization.Require(current, Scopes.CoordinationManage,
            ActorRole.EleosCoordinador, ActorRole.Administrator);
        if (authorized.IsFailure)
            return Result.Failure<InstitutionalProfileView>(authorized.Error);

        var provider = await providers.GetByIdAsync(
            command.ProviderId, cancellationToken);
        if (provider is null)
            return Result.Failure<InstitutionalProfileView>(
                ApplicationErrors.NotFound("Provider"));

        var decided = provider.DecideInstitutionalProfile(
            current.ActorId, clock.UtcNow, command.Approve, command.Note);
        if (decided.IsFailure)
            return Result.Failure<InstitutionalProfileView>(decided.Error);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(InstitutionalProfileViews.Of(provider));
    }
}
