using EleosHope.Domain.Notifications.Aggregates;

namespace EleosHope.Application.Abstractions;

/// <summary>
/// Email settings, bound from the "Email" configuration section, which
/// every environment supplies from its .env file: develop sends from a
/// test account with links to the tunnel public base; production sends
/// from @eleoshope.org with links to the domain. Switching environment
/// is changing .env values, never code. The SMTP password lives only in
/// the real .env file, never in the repository.
/// </summary>
public sealed class EmailOptions
{
    public bool Enabled { get; set; }
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string? SmtpUser { get; set; }
    public string? SmtpPassword { get; set; }
    /// <summary>From address, e.g. avisos@eleoshope.org in production.</summary>
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = "Eleos Hope";
    /// <summary>Public base for links in the mail (tunnel in develop, domain in production).</summary>
    public string PublicBaseUrl { get; set; } = string.Empty;
    /// <summary>Password (default) or OAuth2 (Outlook personal mailbox,
    /// MailKit XOAUTH2 + MSAL, the Kynakee-proven transport).</summary>
    public string AuthMode { get; set; } = "Password";
    public string? OAuthClientId { get; set; }
    public string OAuthTenantId { get; set; } = "consumers";
    public string? OAuthUsername { get; set; }
    /// <summary>Encrypted MSAL token cache file (outside the repo).</summary>
    public string? OAuthCachePath { get; set; }
    /// <summary>Base64 32-byte AES-GCM key for the token cache, .env only.</summary>
    public string? OAuthCacheKey { get; set; }
}

/// <summary>
/// Sends one inbox notice also by email to the recipient actor's
/// registered address. The inbox stays the source of truth: email is
/// the out-of-agent wake-up, never a replacement. Implementations live
/// in Infrastructure; the Worker depends only on this port.
/// </summary>
public interface INotificationEmailSender
{
    /// <summary>
    /// Returns true when a mail was sent, false when email is disabled
    /// or the actor has no registered address. Throws on SMTP failure
    /// so the Worker retry policy can redeliver (the inbox write is
    /// idempotent, so a retry never duplicates the notice).
    /// </summary>
    Task<bool> SendAsync(ActorNotification notification, CancellationToken cancellationToken = default);
}
