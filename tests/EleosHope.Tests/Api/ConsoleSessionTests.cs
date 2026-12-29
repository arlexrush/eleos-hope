using EleosHope.Api.Endpoints;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// In-console session (Arlex, 2026-12-29): login, registration and
/// logout resolve inside the console with minimal validation and
/// human errors that never reveal whether an account exists.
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
    public void Spec_CarriesInConsoleSessionNorm()
    {
        var spec = OnboardingEndpoints.BuildConsoleSpec(
            "https://eleos.example/mcp", "https://eleos.example/");
        Assert.Equal("1.31", OnboardingEndpoints.ConsoleSpecVersion);
        Assert.Contains("credentials: include", spec);
        Assert.Contains("nunca cualquier origen", spec);
        Assert.Contains("Sesión dentro", spec);
        Assert.Contains("sin saltar a ninguna", spec);
        Assert.Contains("/api/session", spec);
        Assert.Contains("RequestVerificationToken", spec);
        Assert.Contains("nunca se guarda en el cliente", spec);
    }

    [Fact]
    public void ParseConsoleOrigins_OnlyExactHttpOriginsSurvive()
    {
        var origins = ConsoleSession.ParseConsoleOrigins(
            "https://muse.ai, https://*.example.com:8443, *, " +
            "https://evil.example/path, ftp://x.example, " +
            "https://user:pass@x.example, no-es-url, https://muse.ai");
        Assert.Equal(
            ["https://muse.ai", "https://*.example.com:8443"], origins);
    }

    [Fact]
    public void ParseConsoleOrigins_EmptyMeansNoCrossSiteSession()
    {
        Assert.Empty(ConsoleSession.ParseConsoleOrigins(null));
        Assert.Empty(ConsoleSession.ParseConsoleOrigins(""));
        Assert.Empty(ConsoleSession.ParseConsoleOrigins("*"));
    }
}
