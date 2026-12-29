using System.Net.Mail;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Minimal, human validation for the in-console session forms
/// (Arlex, 2026-12-29): login, registration and logout resolve inside
/// the console, never by jumping to an external page. The password is
/// typed by the person in the console and sent over HTTPS straight to
/// Eleos; it is never stored in the client, never logged and never
/// passes through the chat or the agent. Errors never reveal whether
/// an account exists.
/// </summary>
public static class ConsoleSession
{
    public const string RateLimitPolicy = "console-auth";

    public const string InvalidCredentialsMessage =
        "Correo o contraseña incorrectos. Revisa los datos e inténtalo de nuevo.";

    public const string RegistrationFailedMessage =
        "No se pudo completar el registro con esos datos. Revisa el correo y la contraseña e inténtalo de nuevo.";

    /// <summary>Returns a human error, or null when the input is usable.</summary>
    public static string? ValidateCredentials(string? email, string? password)
    {
        if (string.IsNullOrWhiteSpace(email) || !IsEmail(email.Trim()))
            return "Escribe un correo válido.";
        if (string.IsNullOrEmpty(password))
            return "Escribe tu contraseña.";
        return null;
    }

    /// <summary>Registration adds display name and the password policy length.</summary>
    public static string? ValidateRegistration(
        string? displayName, string? email, string? password)
    {
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length < 2)
            return "Escribe tu nombre.";
        var credentials = ValidateCredentials(email, password);
        if (credentials is not null)
            return credentials;
        if (password!.Length < 10)
            return "La contraseña debe tener al menos 10 caracteres.";
        return null;
    }

    public static bool IsEmail(string value)
    {
        try
        {
            var address = new MailAddress(value);
            return string.Equals(address.Address, value, StringComparison.OrdinalIgnoreCase)
                && address.Host.Contains('.');
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
