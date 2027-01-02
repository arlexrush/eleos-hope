using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Domain.Cases.Services;

/// <summary>
/// Daily resource limits per person (Arlex, 2027-01-02): the
/// first anti-fraud brake on consumable help. A report's limit
/// is the per-person base multiplied by the people the report
/// names — one person, one multiple; two people, double; three
/// people, triple. Reaching the limit blocks the resource with
/// a clear message; nothing is silently clamped, because a
/// clamped quantity would mobilise help nobody asked for and
/// hide a possible miscount of people.
///
/// Bases per person and day: food 3 rations, water 3 litres,
/// blanket 1, clothing 1, hygiene 1 (one of each kind), and
/// bed or shelter place 1 combined (one sleeping place, by
/// whichever name it is reported or offered). Everything else
/// — shower, transport, accompaniment, healthcare, covered
/// space, electricity, presence — carries no daily cap here:
/// Arlex set figures only for the consumables above.
///
/// A report is a day's need: the cap applies to the standing
/// report, and a new day is a new report. Eleos cannot yet
/// tell two separate reports about the same unnamed person
/// apart without exposing them, so this brake is per report;
/// pattern detection across reports is the next step, with
/// human review, never automatic punishment.
/// </summary>
public static class ResourceDailyLimits
{
    public sealed record Limit(
        string Group, string Label, string Unit, int PerPersonPerDay)
    {
        public int MaxFor(int peopleCount) =>
            PerPersonPerDay * Math.Max(1, peopleCount);
    }

    private static readonly Limit Food =
        new("food", "comida", "raciones", 3);
    private static readonly Limit Water =
        new("water", "agua", "litros", 3);
    private static readonly Limit Blanket =
        new("blanket", "manta", "unidades", 1);
    private static readonly Limit Clothing =
        new("clothing", "ropa", "unidades", 1);
    private static readonly Limit Hygiene =
        new("hygiene", "higiene", "unidades", 1);
    private static readonly Limit Sleeping =
        new("sleeping", "cama o refugio", "plazas", 1);

    public static Limit? ForNeed(NeedType type) => type switch
    {
        NeedType.Food => Food,
        NeedType.Water => Water,
        NeedType.Blanket => Blanket,
        NeedType.Clothing => Clothing,
        NeedType.Hygiene => Hygiene,
        NeedType.Bed or NeedType.Shelter => Sleeping,
        _ => null
    };

    public static Limit? ForResource(ResourceType resource) =>
        resource switch
        {
            ResourceType.Food => Food,
            ResourceType.Water => Water,
            ResourceType.Blanket => Blanket,
            ResourceType.Clothing => Clothing,
            ResourceType.HygieneKit => Hygiene,
            ResourceType.Bed or ResourceType.ShelterPlace => Sleeping,
            _ => null
        };

    /// <summary>
    /// The blocking error when a resulting total passes the
    /// limit, or null when it stands. With
    /// <paramref name="revealNumbers"/> the message carries the
    /// report's own figures (its people, its maximum, its
    /// requested total) so the reporter can correct the count;
    /// without it — an external contributor summing into a
    /// family's report, a provider accepting — the message
    /// names only the public base, never the household's size
    /// or what it already holds.
    /// </summary>
    public static Error? Check(
        Limit limit, int peopleCount, int resultingTotal,
        bool revealNumbers, string code = "case.resource_daily_limit")
    {
        var max = limit.MaxFor(peopleCount);
        if (resultingTotal <= max)
            return null;
        return new Error(code, revealNumbers
            ? $"Límite diario alcanzado: {limit.Label} máximo " +
              $"{limit.PerPersonPerDay} {limit.Unit} por persona " +
              $"y día; para {Math.Max(1, peopleCount)} persona(s) " +
              $"el máximo es {max} y el reporte suma " +
              $"{resultingTotal}. Reduce la cantidad o corrige " +
              "el número de personas."
            : $"Límite diario alcanzado: {limit.Label} máximo " +
              $"{limit.PerPersonPerDay} {limit.Unit} por persona " +
              "y día; este recurso queda bloqueado. Reduce la " +
              "cantidad.");
    }
}
