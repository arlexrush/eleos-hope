namespace EleosHope.Api.Security;

/// <summary>
/// Pure, unit-testable security policies shared by the account and
/// authorization endpoints. Kept free of HttpContext/EF so the rules that
/// guard return URLs, enum input and token scopes can be tested directly.
/// </summary>
public static class ReturnUrlPolicy
{
    /// <summary>
    /// Only same-site absolute paths are acceptable return URLs. Rejects
    /// protocol-relative URLs ("//evil.com"), backslash variants ("/\evil.com",
    /// which some browsers normalise to "//"), absolute URLs and anything
    /// containing whitespace/control characters. Returns "/" when unsafe.
    /// </summary>
    public static string Sanitize(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl))
            return "/";
        var url = returnUrl.Trim();
        if (url.Length == 0 || url[0] != '/')
            return "/";
        if (url.Length > 1 && (url[1] == '/' || url[1] == '\\'))
            return "/";
        if (url.Contains('\\') || url.Any(char.IsControl) || url.Any(char.IsWhiteSpace))
            return "/";
        return Uri.TryCreate(url, UriKind.Relative, out _) ? url : "/";
    }

    public static bool IsSafe(string? returnUrl) =>
        returnUrl is not null && Sanitize(returnUrl) == returnUrl.Trim();
}

public static class EnumParsing
{
    /// <summary>
    /// Parses an enum by name only. Numeric strings ("999", "1") and
    /// comma-combined values that <see cref="Enum.TryParse{TEnum}(string, bool, out TEnum)"/>
    /// would otherwise accept are rejected, as is any undefined value.
    /// </summary>
    public static bool TryParseDefined<TEnum>(string? value, out TEnum parsed)
        where TEnum : struct, Enum
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;
        var text = value.Trim();
        if (text.Contains(',') || long.TryParse(text, out _))
            return false;
        // ActorRole carries legacy aliases ("Coordinator" ->
        // Eleos_Coordinador) that are no longer enum names; the domain
        // parser owns them so old invitations/claims keep working.
        if (typeof(TEnum) == typeof(Domain.Identity.Enums.ActorRole))
        {
            var ok = Domain.Identity.Enums.ActorRoleExtensions.TryParse(text, out var role);
            parsed = (TEnum)(object)role;
            return ok;
        }
        return Enum.TryParse(text, ignoreCase: true, out parsed) && Enum.IsDefined(parsed);
    }
}

public static class ScopePolicy
{
    // OIDC scopes that are not governed by the domain mandate.
    private static readonly string[] AlwaysAllowed =
    [
        global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.OpenId,
        global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.Profile,
        global::OpenIddict.Abstractions.OpenIddictConstants.Scopes.OfflineAccess
    ];

    /// <summary>
    /// Granted scopes = requested ∩ currently active mandate scopes, plus the
    /// OIDC scopes. Applied at authorize time and again on every token
    /// redemption (authorization code and refresh), so scopes removed from
    /// the mandate cannot survive into a newly issued access token.
    /// </summary>
    public static IReadOnlyList<string> IntersectWithMandate(
        IEnumerable<string> requested, IEnumerable<string> mandateScopes)
    {
        var allowed = mandateScopes.ToHashSet(StringComparer.Ordinal);
        return requested
            .Distinct(StringComparer.Ordinal)
            .Where(s => AlwaysAllowed.Contains(s, StringComparer.Ordinal) || allowed.Contains(s))
            .ToList();
    }
}
