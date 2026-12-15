using Microsoft.AspNetCore.Identity;

namespace EleosHope.Infrastructure.Persistence.Auth;

/// <summary>
/// ASP.NET Core Identity account (credentials, lockout, 2FA). The domain
/// <c>Actor</c> is a separate aggregate linked by SubjectId = this user's Id;
/// Identity knows nothing about roles in the network, mandates or zones.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
}
