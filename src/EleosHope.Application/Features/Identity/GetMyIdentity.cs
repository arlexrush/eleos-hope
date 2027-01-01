using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.Features.Providers;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Identity;

/// <summary>
/// The authenticated person's own identity, for the console header
/// (Arlex, 2026-12-29): name and email of the Eleos account behind
/// this session, its attributes, and the server time. Only ever the
/// caller's own session; there is no way to ask about anyone else,
/// so nobody acts believing they are another account
/// (arlexrush@gmail.com vs ignakee@gmail.com).
/// </summary>
public sealed record MyIdentityResponse(
    Guid ActorId,
    string DisplayName,
    string? Email,
    IReadOnlyList<string> Attributes,
    bool IsMonitor,
    bool IsProvider,
    bool IsAdministrator,
    bool IsEleosCoordinador,
    // Own provider profile (Arlex, 2026-12-29): the agent never has to
    // guess it to publish; publish_capacity derives it anyway.
    Guid? ProviderId,
    // "listo" | "creado ahora" (repaired on this read) | "no aplica"
    string ProviderProfileStatus,
    DateTimeOffset ServerTimeUtc,
    // Institutional profile (Slice 4) when this actor declared one:
    // kind, verification status, territory and effective layers, so
    // the agent never claims official competence Eleos has not
    // verified. Null for an ordinary community actor.
    InstitutionalProfileView? InstitutionalProfile = null);

public sealed class GetMyIdentityHandler(
    IActorRepository actors,
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    IAccountEmailLookup accountEmails,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<MyIdentityResponse>> HandleAsync(
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CommitmentsRespond,
            ActorRole.Monitor, ActorRole.Provider,
            ActorRole.EleosCoordinador, ActorRole.Administrator);
        if (authorized.IsFailure)
            return Result.Failure<MyIdentityResponse>(authorized.Error);

        var actor = await actors.GetByIdAsync(current.ActorId, cancellationToken);
        if (actor is null)
            return Result.Failure<MyIdentityResponse>(ApplicationErrors.NotFound("Authenticated actor"));

        var email = await accountEmails.GetEmailBySubjectIdAsync(
            actor.SubjectId, cancellationToken);
        var role = actor.Role.Normalize();
        var attributes = new List<string>();
        if (role.Has(ActorRole.Monitor)) attributes.Add("monitor");
        if (role.Has(ActorRole.Provider)) attributes.Add("proveedor");
        if (role.Has(ActorRole.EleosCoordinador)) attributes.Add("eleos_coordinador");
        if (role.Has(ActorRole.Administrator)) attributes.Add("administrador");

        // Every volunteer/coordinator carries a provider profile from
        // registration; accounts from before that are repaired on this
        // read so publishing never answers "provider not found".
        Guid? providerId = null;
        var providerProfileStatus = "no aplica";
        InstitutionalProfileView? institutionalProfile = null;
        if (role.IsVolunteer() || role.Has(ActorRole.EleosCoordinador))
        {
            var profile = await ProviderProfile.EnsureOwnAsync(
                providers, actor, cancellationToken);
            if (profile.IsFailure)
                return Result.Failure<MyIdentityResponse>(profile.Error);
            providerId = profile.Value.Provider.Id;
            providerProfileStatus = profile.Value.CreatedNow ? "creado ahora" : "listo";
            if (profile.Value.Provider.InstitutionalStatus
                != EleosHope.Domain.Providers.Enums.InstitutionalVerificationStatus.None)
                institutionalProfile =
                    InstitutionalProfileViews.Of(profile.Value.Provider);
            if (profile.Value.CreatedNow)
                await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        else if (await providers.GetByActorIdAsync(actor.Id, cancellationToken) is { } own)
        {
            providerId = own.Id;
            providerProfileStatus = "listo";
            if (own.InstitutionalStatus
                != EleosHope.Domain.Providers.Enums.InstitutionalVerificationStatus.None)
                institutionalProfile = InstitutionalProfileViews.Of(own);
        }

        return Result.Success(new MyIdentityResponse(
            actor.Id,
            actor.DisplayName,
            email,
            attributes,
            role.Has(ActorRole.Monitor),
            role.Has(ActorRole.Provider),
            role.Has(ActorRole.Administrator),
            role.Has(ActorRole.EleosCoordinador),
            providerId,
            providerProfileStatus,
            clock.UtcNow,
            institutionalProfile));
    }
}
