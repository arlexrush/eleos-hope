using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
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
    DateTimeOffset ServerTimeUtc);

public sealed class GetMyIdentityHandler(
    IActorRepository actors,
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

        return Result.Success(new MyIdentityResponse(
            actor.Id,
            actor.DisplayName,
            email,
            attributes,
            role.Has(ActorRole.Monitor),
            role.Has(ActorRole.Provider),
            role.Has(ActorRole.Administrator),
            role.Has(ActorRole.EleosCoordinador),
            clock.UtcNow));
    }
}
