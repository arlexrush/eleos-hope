namespace EleosHope.Domain.Cases.Enums;

/// <summary>
/// Event type of an incident, per layer, from the universal incident
/// ontology (docs/ontologia-incidencias.md v0.2). The catalog in
/// <see cref="EleosHope.Domain.Cases.Ontology.IncidentCatalog"/>
/// declares each type's layer, the actor layers that attend it, the
/// typed variables the agent collects and the needs that usually
/// cover it. No type moves money or donations (Arlex, 2026-12-31).
/// </summary>
public enum IncidentEventType
{
    // Layer 1 — Individual.
    LonelinessCompany,
    EmotionalDistressSignal,
    FoodWater,
    ShelterClothingHygiene,
    SleepShelter,
    HousingHabitat,
    ElectricityCharging,
    Transport,
    AccompanimentToAppointment,
    // Non-urgent healthcare support; with urgency the agent
    // classifies layer 3 instead (ontology mapping of Healthcare).
    HealthcareSupport,

    // Layer 2 — Family / household.
    HouseholdWithoutFood,
    HouseholdEmergency,
    CohabitationDifficulties,
    ConflictWithThirdParty,
    CaregiverOverwhelmed,

    // Layer 3 — Emergency and healthcare, including the social
    // services of each locality.
    InjuredOrUnconscious,
    NonVitalHealthCrisis,
    MentalHealthCrisisWithRisk,
    ExtremeWeatherExposure,
    UrgentLocalSocialNeed,
    MinorOrDependentAtRisk,

    // Layer 4 — Catastrophe, including wars, military conflicts and
    // conflicts of violence.
    DisasterAlertPrevention,
    ArmedConflictCollectiveViolence,
    DisasterImpactOngoing,
    PostDisasterBasicNeeds,
    PostDisasterReunification,
    PostDisasterReconstruction
}
