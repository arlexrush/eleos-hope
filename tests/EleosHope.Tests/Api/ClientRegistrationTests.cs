using EleosHope.Api.Security;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// Agent-owner binding (Arlex, 2026-12-29): a personal agent may
/// only ever authenticate in Eleos as its owner — e.g. this Muse
/// agent only as the Muse account owner, never as another Eleos
/// account. The server binds by mandate: while a DCR client has a
/// valid grant for one subject, authorizing it as a different
/// subject is rejected; the owner's express revocation (logout)
/// or grant expiry releases it. DCR registration is deliberately
/// not idempotent by client_name + redirect_uris: that pair is not
/// an identity (every Muse agent presents the same), so sharing
/// one client_id would lock other legitimate agents out.
/// </summary>
public class ClientRegistrationTests
{
    [Fact]
    public void OwnerBinding_FirstAuthorizationFixesTheOwner()
    {
        // No valid grants yet: the first account to authorize
        // becomes the owner this agent is bound to.
        Assert.True(AgentOwnerBinding.IsAllowed(
            "dcr-abc", "owner-subject", []));
        // The owner reauthorizing their own agent is fine.
        Assert.True(AgentOwnerBinding.IsAllowed(
            "dcr-abc", "owner-subject", ["owner-subject", "owner-subject"]));
    }

    [Fact]
    public void OwnerBinding_RejectsAnotherAccountWhileMandateValid()
    {
        Assert.False(AgentOwnerBinding.IsAllowed(
            "dcr-abc", "other-subject", ["owner-subject"]));
        Assert.False(AgentOwnerBinding.IsAllowed(
            "dcr-abc", "other-subject", ["other-subject", "owner-subject"]));
    }

    [Fact]
    public void OwnerBinding_SeededSharedClientsAreNotBound()
    {
        // Binding a seeded/shared client to its first user would
        // lock out every other legitimate agent using it.
        Assert.True(AgentOwnerBinding.IsAllowed(
            "eleos-console", "other-subject", ["owner-subject"]));
        Assert.True(AgentOwnerBinding.IsAllowed(
            null, "other-subject", ["owner-subject"]));
        Assert.False(AgentOwnerBinding.IsBoundClient("eleos-console"));
        Assert.True(AgentOwnerBinding.IsBoundClient("dcr-abc"));
    }
}
