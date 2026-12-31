using System.Security.Cryptography;
using System.Text;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Identity.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Features.Identity;

/// <summary>
/// Issues the one-time embed pass for the Eleos-served console
/// (Arlex, 2026-12-31). The agent, authenticated by the owner's
/// OAuth mandate, asks for a pass and presents
/// <c>{Eleos base}/consola?pase=…</c> inside its environment; the
/// console redeems it once, inside the frame, for an embed session
/// tied to that same mandate. When the platform cannot embed, the
/// agent gives the plain top-level «Mi consola» link instead.
///
/// The pass is 32 random bytes, base64url; only its SHA-256 hash is
/// stored, it expires in minutes, it redeems exactly once, and the
/// stored row audits issuance and redemption. The URL carries the
/// pass and nothing else — no name, email or account id.
/// </summary>
public sealed record ConsoleEmbedPassResponse(
    string Path,
    DateTimeOffset ExpiresAtUtc);

public sealed class IssueConsoleEmbedPassHandler(
    IActorRepository actors,
    IConsoleEmbedPassRepository passes,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<ConsoleEmbedPassResponse>> HandleAsync(
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReadOwn,
            ActorRole.Monitor, ActorRole.Provider,
            ActorRole.EleosCoordinador, ActorRole.Administrator);
        if (authorized.IsFailure)
            return Result.Failure<ConsoleEmbedPassResponse>(authorized.Error);
        if (!current.HasScope(Scopes.CommitmentsRespond))
            return Result.Failure<ConsoleEmbedPassResponse>(
                ApplicationErrors.Forbidden(
                    $"Missing scope '{Scopes.CommitmentsRespond}'."));

        var actor = await actors.GetByIdAsync(current.ActorId, cancellationToken);
        if (actor is null)
            return Result.Failure<ConsoleEmbedPassResponse>(
                ApplicationErrors.NotFound("Authenticated actor"));

        // Tied to the owner's mandate: an active mandate carrying the
        // console scopes. No active mandate, no pass — a suspended or
        // revoked owner cannot mint an embed session.
        var mandate = actor.Mandates
            .Where(m => m.IsActive
                && m.Allows(Scopes.CasesReadOwn)
                && m.Allows(Scopes.CommitmentsRespond))
            .OrderByDescending(m => m.GrantedAt)
            .FirstOrDefault();
        if (mandate is null)
            return Result.Failure<ConsoleEmbedPassResponse>(
                ApplicationErrors.Forbidden(
                    "No active mandate can open the console."));

        var pass = Base64Url(RandomNumberGenerator.GetBytes(32));
        var issued = ConsoleEmbedPass.Issue(
            Hash(pass), actor.Id, mandate.Id, clock.UtcNow);
        await passes.AddAsync(issued, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(new ConsoleEmbedPassResponse(
            "/consola?pase=" + pass, issued.ExpiresAt));
    }

    /// <summary>SHA-256 hex of a pass; the only form ever stored.</summary>
    public static string Hash(string pass) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(pass)))
            .ToLowerInvariant();

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
