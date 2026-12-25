using EleosHope.Domain.Identity.Enums;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace EleosHope.Infrastructure.Persistence;

/// <summary>
/// ActorRole is persisted as text. The coordinating software identity is
/// written "Eleos_Coordinador" (Arlex, 2026-12-19); legacy rows reading
/// "Coordinator", "Monitor" or "Provider" still load (the migration
/// rewrites them to "Eleos_Coordinador" / "Volunteer").
/// </summary>
public static class ActorRoleConversion
{
    public static readonly ValueConverter<ActorRole, string> Converter = new(
        role => role.ToPersistedName(),
        text => Parse(text));

    private static ActorRole Parse(string text) =>
        ActorRoleExtensions.TryParse(text, out var role)
            ? role.Normalize()
            : throw new InvalidOperationException($"Unknown persisted actor role '{text}'.");
}
