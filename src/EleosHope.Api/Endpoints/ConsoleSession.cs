using System.Net.Mail;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Minimal, human validation for the Eleos web account forms
/// (login and registration on the auth host). Identity in the
/// console is bound to the agent owner who granted the OAuth
/// mandate (Arlex, 2026-12-29): there is no free password login
/// inside the console and no cross-site console session, so these
/// forms only ever run same-site on Eleos pages. Errors never
/// reveal whether an account exists.
/// </summary>
public static class ConsoleSession
{
    public const string RateLimitPolicy = "account-auth";

    public const string InvalidCredentialsMessage =
        "Correo o contraseña incorrectos. Revisa los datos e inténtalo de nuevo.";

    public const string RegistrationFailedMessage =
        "No se pudo completar el registro. Inténtalo de nuevo.";

    /// <summary>Returns a human error, or null when the input is usable.</summary>
    public static string? ValidateCredentials(string? email, string? password)
    {
        if (string.IsNullOrWhiteSpace(email) || !IsEmail(email.Trim()))
            return "Escribe un correo válido.";
        if (string.IsNullOrEmpty(password))
            return "Escribe tu contraseña.";
        return null;
    }

    /// <summary>
    /// Passwordless volunteer registration (Arlex, 2026-12-29):
    /// no username, no password — only a display name to confirm
    /// joining. The account is bound to the agent mandate; there
    /// is no second password door for volunteers.
    /// </summary>
    public static string? ValidateRegistration(string? displayName) =>
        string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length < 2
            ? "Escribe tu nombre."
            : null;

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
