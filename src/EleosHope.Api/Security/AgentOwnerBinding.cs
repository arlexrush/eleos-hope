using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace EleosHope.Api.Security;

/// <summary>
/// Agent-owner binding (Arlex, 2026-12-29): a personal agent may only
/// ever authenticate in Eleos as its owner — the account that first
/// authorized it (e.g. this Muse agent only as the Muse account
/// owner, never as another Eleos account). The server cannot see the
/// agent platform's account, so it binds by mandate: while a
/// dynamically-registered client has a valid authorization or token
/// for one subject, authorizing that same client as a different
/// subject is rejected. The binding is released only when the owner
/// expressly revokes (web logout revokes their tokens and
/// authorizations) or the grants expire.
///
/// Only DCR clients ("dcr-*", one registration = one personal agent
/// instance) are bound. Seeded/shared clients are not: binding a
/// shared client to its first user would lock out every other
/// legitimate agent using it. For the same reason DCR registration
/// is NOT idempotent by client_name + redirect_uris: that pair is
/// not an identity (every Muse agent presents the same), so
/// reusing one client_id across people would either lock the rest
/// out or let one person's agent act as another.
///
/// Honest limit: an agent that registers again gets a new client_id
/// and the server cannot tell it is the same agent account; the
/// console/agent norm (spec v1.33) is what forbids it from
/// authenticating as anyone but its owner.
/// </summary>
public static class AgentOwnerBinding
{
    public static bool IsBoundClient(string? clientId) =>
        clientId is not null
        && clientId.StartsWith("dcr-", StringComparison.Ordinal);

    /// <summary>
    /// Pure policy: the current subject may authorize only when no
    /// valid grant of this client belongs to a different subject.
    /// </summary>
    public static bool IsAllowed(
        string? clientId, string currentSubject,
        IEnumerable<string?> validGrantSubjects) =>
        !IsBoundClient(clientId)
        || validGrantSubjects.All(subject =>
            subject is null
            || string.Equals(subject, currentSubject, StringComparison.Ordinal));

    public static async Task<bool> IsAllowedAsync(
        string? clientId, string currentSubject,
        IOpenIddictApplicationManager applications,
        IOpenIddictAuthorizationManager authorizations,
        IOpenIddictTokenManager tokens,
        CancellationToken cancellationToken)
    {
        if (!IsBoundClient(clientId))
            return true;

        var application = await applications.FindByClientIdAsync(
            clientId!, cancellationToken);
        if (application is null)
            return true; // OpenIddict itself rejects unknown clients.
        var applicationId = await applications.GetIdAsync(
            application, cancellationToken);
        if (applicationId is null)
            return true;

        var subjects = new List<string?>();
        await foreach (var authorization in authorizations
            .FindByApplicationIdAsync(applicationId, cancellationToken))
        {
            if (await authorizations.HasStatusAsync(
                    authorization, Statuses.Valid, cancellationToken))
                subjects.Add(await authorizations.GetSubjectAsync(
                    authorization, cancellationToken));
        }
        await foreach (var token in tokens
            .FindByApplicationIdAsync(applicationId, cancellationToken))
        {
            if (await tokens.HasStatusAsync(
                    token, Statuses.Valid, cancellationToken))
                subjects.Add(await tokens.GetSubjectAsync(
                    token, cancellationToken));
        }

        return IsAllowed(clientId, currentSubject, subjects);
    }
}
