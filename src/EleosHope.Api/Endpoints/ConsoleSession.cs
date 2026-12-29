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

    /// <summary>CORS policy for the in-console session endpoints only.</summary>
    public const string CorsPolicy = "console-session";

    /// <summary>
    /// Parses the configured console origins (CSV). Only exact
    /// http(s) origins survive: scheme + host + optional port, or a
    /// wildcard subdomain such as https://*.example.com. A bare "*",
    /// paths, queries and userinfo are rejected, so credentials are
    /// never allowed for just any origin (Arlex, 2026-12-29: the
    /// console runs on a different origin than Eleos).
    /// </summary>
    public static string[] ParseConsoleOrigins(string? csv) =>
        (csv ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(NormalizeOrigin)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static string? NormalizeOrigin(string value)
    {
        var wildcard = value.Contains("://*.", StringComparison.Ordinal);
        var probe = wildcard ? value.Replace("://*.", "://wildcard.", StringComparison.Ordinal) : value;
        if (!Uri.TryCreate(probe, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.AbsolutePath != "/"
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || string.IsNullOrWhiteSpace(uri.Host))
            return null;
        var host = wildcard ? "*." + uri.Host["wildcard.".Length..] : uri.Host;
        return uri.IsDefaultPort
            ? $"{uri.Scheme}://{host}"
            : $"{uri.Scheme}://{host}:{uri.Port}";
    }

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
