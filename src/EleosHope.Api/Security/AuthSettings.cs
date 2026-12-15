namespace EleosHope.Api.Security;

/// <summary>
/// Auth configuration (section "Auth"). Issuer/resource default to the
/// production names; local development overrides them in
/// appsettings.Development.json. No secrets here: certificate passwords and
/// the bootstrap admin password come from user-secrets/environment.
/// </summary>
public sealed class AuthSettings
{
    public string Issuer { get; set; } = "https://auth.eleoshope.org/";
    /// <summary>Audience/resource indicator of the MCP endpoint (RFC 8707).</summary>
    public string Resource { get; set; } = "https://mcp.eleoshope.org/mcp";
    public string? SigningCertificatePath { get; set; }
    public string? SigningCertificatePassword { get; set; }
    public string? EncryptionCertificatePath { get; set; }
    public string? EncryptionCertificatePassword { get; set; }
    /// <summary>First administrator, seeded only when no user exists yet.</summary>
    public string? BootstrapAdminEmail { get; set; }
    public string? BootstrapAdminPassword { get; set; }
    public List<ClientSettings> Clients { get; set; } = [];

    public sealed class ClientSettings
    {
        public string ClientId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public List<string> RedirectUris { get; set; } = [];
        public List<string> PostLogoutRedirectUris { get; set; } = [];
    }
}
