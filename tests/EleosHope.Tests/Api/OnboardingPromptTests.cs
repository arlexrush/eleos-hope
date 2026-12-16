using EleosHope.Api.Endpoints;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// /unirse recommends Muse and Gemini (copy + open, one tap); ChatGPT and
/// Claude stay as secondary preloaded links. The prompt points at the
/// canonical console specification and carries the anti-simulation rule.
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
        Assert.Contains("/unirse/consola", prompt);
        Assert.Contains("REGLA DURA", prompt);
        Assert.Contains("no inventes", prompt);
        Assert.Contains("Reutiliza la consola", prompt);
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
    [Fact]
    public void ConsoleSpec_IsVersionedAndCarriesAntiSimulationRule()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(Resource, Issuer);

        Assert.Contains("v" + OnboardingEndpoints.ConsoleSpecVersion, spec);
        Assert.Contains(Resource, spec);
        Assert.Contains("no simular", spec);
        Assert.Contains("create_case", spec);
        Assert.Contains("112", spec);
    }
}
