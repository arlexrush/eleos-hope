namespace EleosHope.Api.Security;

/// <summary>
/// The public base URLs Eleos announces, derived only from configuration
/// (Auth:Issuer / Auth:Resource in the .env file): the Dev Tunnels URL in
/// development, auth/mcp.eleoshope.org in production. Nothing public is
/// ever derived from the request host, so internal addresses (api:5080)
/// or localhost cannot leak into discovery, the join prompt or the
/// console specification when the .env carries the public base.
/// </summary>
public sealed record PublicBaseUrls(
    string IssuerBase,
    string Resource,
    string ResourceBase,
    IReadOnlyList<string> AllowedHosts)
{
    public static PublicBaseUrls From(string issuer, string resource)
    {
        var issuerUri = new Uri(issuer, UriKind.Absolute);
        var resourceUri = new Uri(resource, UriKind.Absolute);
        return new PublicBaseUrls(
            IssuerBase: issuer.TrimEnd('/'),
            Resource: resource,
            // Resource without its path: https://host/mcp -> https://host
            ResourceBase: resourceUri.GetLeftPart(UriPartial.Authority),
            AllowedHosts: new[] { issuerUri.Authority, resourceUri.Authority }
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList());
    }

    /// <summary>
    /// A forwarded host is honoured only when it is exactly one of the
    /// configured public hosts. Anything else (spoofed header, internal
    /// container name) is rejected, closing host-header injection even
    /// though the header only arrives from the known Gateway proxy.
    /// </summary>
    public bool IsAllowedForwardedHost(string? forwardedHost) =>
        !string.IsNullOrWhiteSpace(forwardedHost) &&
        AllowedHosts.Contains(forwardedHost.Trim(), StringComparer.OrdinalIgnoreCase);
}
