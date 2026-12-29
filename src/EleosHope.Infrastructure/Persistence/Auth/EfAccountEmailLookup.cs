using EleosHope.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace EleosHope.Infrastructure.Persistence.Auth;

/// <summary>
/// Reads the email of the Identity account behind a domain actor.
/// Used only for the authenticated person's own identity header
/// (get_my_identity); never to enumerate other people's accounts.
/// </summary>
public sealed class EfAccountEmailLookup(AuthDbContext db) : IAccountEmailLookup
{
    public async Task<string?> GetEmailBySubjectIdAsync(
        string subjectId, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(subjectId, out var userId))
            return null;
        var email = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Email)
            .FirstOrDefaultAsync(cancellationToken);
        // Passwordless volunteers carry an internal placeholder
        // email; it is not their email and is never shown as such.
        return email is not null
            && email.EndsWith("@eleos.local", StringComparison.OrdinalIgnoreCase)
            ? null
            : email;
    }
}
