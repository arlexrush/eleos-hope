namespace EleosHope.Api.Security;

/// <summary>
/// Auth configuration (section "Auth"). Issuer and resource have no
/// defaults: they come from the environment file (.env.dev / .env.prod)
/// via AUTH_ISSUER / AUTH_RESOURCE. No secrets here: certificate passwords
/// and the bootstrap admin password come from the environment too.
/// </summary>
public sealed class AuthSettings
{
    public string Issuer { get; set; } = string.Empty;
    /// <summary>Audience/resource indicator of the MCP endpoint (RFC 8707).</summary>
    public string Resource { get; set; } = string.Empty;
    public string? SigningCertificatePath { get; set; }
    public string? SigningCertificatePassword { get; set; }
    public string? EncryptionCertificatePath { get; set; }
    public string? EncryptionCertificatePassword { get; set; }
    /// <summary>
    /// Development only: directory (a volume in compose) where the
    /// self-signed signing/encryption certificates are generated once
    /// and persisted, so agent sessions survive Api recreates.
    /// Production ignores it and requires the mounted certificates.
    /// </summary>
    public string? DevelopmentCertificateDirectory { get; set; }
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
