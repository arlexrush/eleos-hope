namespace EleosHope.Domain.Identity.Enums;

/// <summary>
/// Attributes an actor carries in the network. Monitor and Provider are
/// combinable volunteer attributes, not exclusive roles: every volunteer
/// gets both by default at registration (Arlex, 2026-12-19) — offering
/// nothing simply means publishing no offer, and reporting nothing means
/// filing no case; the attribute stays for when they want it.
///
/// <see cref="EleosCoordinador"/> (visible/persisted name
/// "Eleos_Coordinador") is the identity of the coordinating software
/// itself — Eleos reserves, finds resources, suspends/reactivates and
/// invites; it is not a role a volunteer registers for, and no human
/// signs up as Eleos_Coordinador. <see cref="Administrator"/> is the
/// owner's bootstrap key. Both are separate from the volunteer
/// attributes, never granted by default and never merged into them.
///
/// Persisted as text ("Volunteer", "Eleos_Coordinador", ...); legacy
/// rows reading "Monitor"/"Provider" normalise to <see cref="Volunteer"/>
/// and legacy "Coordinator" reads as <see cref="EleosCoordinador"/>
/// (migration/backfill rewrites both).
/// </summary>
[Flags]
public enum ActorRole
{
    None = 0,
    Monitor = 1,
    Provider = 2,

    /// <summary>Every volunteer: monitor and provider at once.</summary>
    Volunteer = Monitor | Provider,

    /// <summary>
    /// Eleos_Coordinador: the coordinating software's own identity
    /// (logistics operation), not a human registration role.
    /// </summary>
    EleosCoordinador = 4,

    /// <summary>The owner's bootstrap key account.</summary>
    Administrator = 8
}

public static class ActorRoleExtensions
{
    /// <summary>True when <paramref name="role"/> carries the attribute.</summary>
    public static bool Has(this ActorRole role, ActorRole attribute) =>
        attribute != ActorRole.None && (role & attribute) == attribute;

    public static bool IsVolunteer(this ActorRole role) =>
        role.Has(ActorRole.Monitor) && role.Has(ActorRole.Provider);

    public static bool IsEleosCoordinadorOrAdministrator(this ActorRole role) =>
        role.Has(ActorRole.EleosCoordinador) || role.Has(ActorRole.Administrator);

    /// <summary>
    /// Legacy single-attribute volunteer values (Monitor or Provider
    /// alone, from before the double attribute) normalise to Volunteer;
    /// privileged roles pass through untouched.
    /// </summary>
    public static ActorRole Normalize(this ActorRole role) =>
        role is ActorRole.Monitor or ActorRole.Provider ? ActorRole.Volunteer : role;

    /// <summary>
    /// Only the named values are valid stored roles. Arbitrary flag
    /// combinations (e.g. EleosCoordinador|Monitor) are not a role Eleos
    /// grants, so they are rejected wherever a role enters the system.
    /// </summary>
    public static bool IsValidRole(this ActorRole role) =>
        role is ActorRole.Monitor or ActorRole.Provider or ActorRole.Volunteer
            or ActorRole.EleosCoordinador or ActorRole.Administrator;

    /// <summary>
    /// The persisted/visible name. EleosCoordinador is written
    /// "Eleos_Coordinador" (Arlex, 2026-12-19: who coordinates is the
    /// Eleos software, not a user); every other role uses its enum name.
    /// </summary>
    public static string ToPersistedName(this ActorRole role) =>
        role == ActorRole.EleosCoordinador ? "Eleos_Coordinador" : role.ToString();

    /// <summary>
    /// Parses a persisted/claim/invitation role name. Accepts the
    /// visible "Eleos_Coordinador", the C# name and the legacy
    /// "Coordinator"; numeric and comma-combined values are rejected.
    /// </summary>
    public static bool TryParse(string? value, out ActorRole role)
    {
        role = ActorRole.None;
        if (string.IsNullOrWhiteSpace(value))
            return false;
        var text = value.Trim();
        if (text.Contains(',') || long.TryParse(text, out _))
            return false;
        if (text.Equals("Eleos_Coordinador", StringComparison.OrdinalIgnoreCase)
            || text.Equals("Coordinator", StringComparison.OrdinalIgnoreCase))
        {
            role = ActorRole.EleosCoordinador;
            return true;
        }
        return Enum.TryParse(text, ignoreCase: true, out role) && role.IsValidRole();
    }
}
