using EleosHope.Api.Endpoints;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// The /unirse page hands the person direct agent links with the prompt
/// preloaded where the platform allows it, plus a copy fallback.
/// </summary>
public sealed class OnboardingPromptTests
{
    private const string Resource = "https://mcp.eleoshope.org/mcp";
    private const string Issuer = "https://auth.eleoshope.org/";

    [Fact]
    public void Prompt_IsConciseAndCarriesConnectorAndIssuer()
    {
        var prompt = OnboardingEndpoints.BuildJoinPrompt(Resource, Issuer);

        Assert.True(prompt.Length < 1500, $"Prompt is {prompt.Length} chars.");
        Assert.Contains(Resource, prompt);
        Assert.Contains("https://auth.eleoshope.org", prompt);
        Assert.Contains("/unirse", prompt);
        Assert.Contains("artefacto", prompt);
        Assert.Contains("sin exponer", prompt);
    }

    [Fact]
    public void AgentLinks_CarryUrlEncodedPrompt()
    {
        var prompt = OnboardingEndpoints.BuildJoinPrompt(Resource, Issuer);
        var (chatGpt, claude) = OnboardingEndpoints.BuildAgentLinks(prompt);

        Assert.StartsWith("https://chatgpt.com/?q=", chatGpt);
        Assert.StartsWith("https://claude.ai/new?q=", claude);
        // The connector URL travels encoded, never as raw query text.
        Assert.Contains(Uri.EscapeDataString(Resource), chatGpt);
        Assert.Contains(Uri.EscapeDataString(Resource), claude);
        Assert.DoesNotContain(" ", chatGpt);
        Assert.DoesNotContain(" ", claude);
    }
}
