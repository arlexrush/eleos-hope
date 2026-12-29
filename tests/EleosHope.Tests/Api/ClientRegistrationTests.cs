using EleosHope.Api.Endpoints;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// Dynamic client registration persistence (Arlex, 2026-12-29):
/// reauthorizing the agent as another account failed with OpenIddict
/// ID2052 "client_id is invalid". Clients persist in PostgreSQL and
/// registration is idempotent for the same agent, so re-registering
/// returns the existing client_id; logout revokes only the person's
/// grants and never deletes the client.
/// </summary>
public class ClientRegistrationTests
{
    private static readonly string[] Redirects = ["https://agent.example/oauth/callback"];

    [Fact]
    public void IsSameClient_MatchesSameNameAndRedirectSet()
    {
        Assert.True(ClientRegistrationEndpoints.IsSameClient(
            "dcr-abc", "Muse", Redirects, "Muse", Redirects));
        // Order does not matter, the set does.
        Assert.True(ClientRegistrationEndpoints.IsSameClient(
            "dcr-abc", "Muse",
            ["https://a.example/cb", "https://b.example/cb"],
            "Muse",
            ["https://b.example/cb", "https://a.example/cb"]));
    }

    [Fact]
    public void IsSameClient_RejectsDifferentAgentOrRedirects()
    {
        Assert.False(ClientRegistrationEndpoints.IsSameClient(
            "dcr-abc", "Muse", Redirects, "Gemini", Redirects));
        Assert.False(ClientRegistrationEndpoints.IsSameClient(
            "dcr-abc", "Muse", Redirects, "Muse",
            ["https://other.example/callback"]));
        Assert.False(ClientRegistrationEndpoints.IsSameClient(
            "dcr-abc", "Muse", Redirects, "Muse",
            ["https://agent.example/oauth/callback", "https://extra.example/cb"]));
    }

    [Fact]
    public void IsSameClient_NeverMatchesSeededOrUnknownClients()
    {
        // Config-seeded clients are not handed out by DCR idempotency.
        Assert.False(ClientRegistrationEndpoints.IsSameClient(
            "eleos-console", "Muse", Redirects, "Muse", Redirects));
        Assert.False(ClientRegistrationEndpoints.IsSameClient(
            null, "Muse", Redirects, "Muse", Redirects));
    }
}
