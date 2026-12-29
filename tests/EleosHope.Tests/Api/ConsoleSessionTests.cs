using EleosHope.Api.Endpoints;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// Web account forms + identity bound to the agent owner (Arlex,
/// 2026-12-29): no free password login inside the console; minimal
/// validation and human errors that never reveal whether an
/// account exists.
/// </summary>
public class ConsoleSessionTests
{
    [Fact]
    public void ValidateCredentials_RejectsBadEmailAndMissingPassword()
    {
        Assert.NotNull(ConsoleSession.ValidateCredentials("no-es-correo", "secreto-largo"));
        Assert.NotNull(ConsoleSession.ValidateCredentials("", "secreto-largo"));
        Assert.NotNull(ConsoleSession.ValidateCredentials("persona@ejemplo.es", ""));
        Assert.Null(ConsoleSession.ValidateCredentials("persona@ejemplo.es", "secreto-largo"));
    }

    [Fact]
    public void ValidateRegistration_RequiresNameAndTenCharPassword()
    {
        Assert.NotNull(ConsoleSession.ValidateRegistration("", "persona@ejemplo.es", "secreto-largo"));
        Assert.NotNull(ConsoleSession.ValidateRegistration("Ana", "persona@ejemplo.es", "corta"));
        Assert.Null(ConsoleSession.ValidateRegistration("Ana", "persona@ejemplo.es", "secreto-largo"));
    }

    [Fact]
    public void Errors_NeverRevealWhetherAccountExists()
    {
        Assert.DoesNotContain("existe", ConsoleSession.InvalidCredentialsMessage);
        Assert.DoesNotContain("registrado", ConsoleSession.RegistrationFailedMessage);
        Assert.DoesNotContain("ya", ConsoleSession.RegistrationFailedMessage);
    }

    [Fact]
    public void Spec_BindsIdentityToAgentOwner()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(
            "https://eleos.example/mcp", "https://eleos.example/");
        Assert.Equal("1.33", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("Identidad", spec);
        Assert.Contains("amarrada al dueño del agente", spec);
        Assert.Contains("no se puede autenticar", spec);
        Assert.Contains("cualquier usuario desde una consola ajena", spec);
        Assert.Contains("No hay login libre con contraseña dentro de la", spec);
        // This agent only authenticates as its owner (Arlex,
        // 2026-12-29): no account switching in the console; a
        // two-account test needs another person with their own
        // agent, or the owner's own offer.
        Assert.Contains("Este agente solo se autentica como su dueño", spec);
        Assert.Contains("rechaza autorizarlo como otra", spec);
        Assert.Contains("otra persona con su propio agente", spec);
        Assert.Contains("oferta propia del dueño", spec);
        Assert.DoesNotContain("| Cambiar de cuenta |", spec);
        Assert.DoesNotContain("revocar y reautorizar", spec);
        Assert.Contains("crea la cuenta y el mandato juntos", spec);
        Assert.Contains("get_my_identity", spec);
        // The retired in-console cookie/CORS session is gone.
        Assert.DoesNotContain("/api/session", spec);
        Assert.DoesNotContain("credentials: include", spec);
        Assert.DoesNotContain("RequestVerificationToken, dentro de la consola", spec);
    }
}
