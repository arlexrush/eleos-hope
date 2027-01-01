using EleosHope.Domain.Cases.Enums;

namespace EleosHope.Domain.Cases.Ontology;

/// <summary>Kind of a typed incident variable value.</summary>
public enum IncidentVariableKind
{
    Text,
    Number,
    Boolean,
    Choice
}

/// <summary>
/// One typed variable the agent collects for an event type
/// (ontology v0.2: without a taxonomy there are no correct
/// questions). Required variables are only those without which the
/// type cannot be attended safely — the emotional signal and its
/// risk flag, the immediate-risk flags of layer 3 — so reports made
/// before the ontology (needs only) keep working unchanged.
/// </summary>
public sealed record IncidentVariableDefinition(
    string Key,
    IncidentVariableKind Kind,
    bool Required,
    string Label,
    IReadOnlyList<string>? Choices = null);

/// <summary>
/// Catalog entry of one event type: its layer, the actor layers that
/// attend it (the layers decide who receives the incident, not mere
/// closeness — Arlex, 2026-12-31), its typed variables and the needs
/// that usually cover it.
/// </summary>
public sealed record IncidentTypeDefinition(
    IncidentEventType Type,
    IncidentLayer Layer,
    string Label,
    IReadOnlyList<IncidentLayer> AttendingLayers,
    IReadOnlyList<IncidentVariableDefinition> Variables,
    IReadOnlyList<NeedType> SuggestedNeeds);

/// <summary>
/// The universal incident ontology as data (Slice 1 of
/// docs/ontologia-incidencias.md v0.2). All four layers are modelled
/// from the start; coordination behaviour per layer arrives by
/// slices (family in Slice 3, emergency in Slice 4, catastrophe in
/// Slice 5 — all incorporated). Official actors attend inside the
/// network as members,
/// never through phone numbers handed out by Eleos.
/// </summary>
public static class IncidentCatalog
{
    private static IncidentVariableDefinition Text(string key, string label, bool required = false) =>
        new(key, IncidentVariableKind.Text, required, label);

    private static IncidentVariableDefinition Number(string key, string label) =>
        new(key, IncidentVariableKind.Number, false, label);

    private static IncidentVariableDefinition Bool(string key, string label, bool required = false) =>
        new(key, IncidentVariableKind.Boolean, required, label);

    private static IncidentVariableDefinition Choice(
        string key, string label, params string[] choices) =>
        new(key, IncidentVariableKind.Choice, false, label, choices);

    private static readonly IncidentLayer[] IndividualOnly = [IncidentLayer.Individual];
    private static readonly IncidentLayer[] IndividualFamily =
        [IncidentLayer.Individual, IncidentLayer.Family];
    private static readonly IncidentLayer[] IndividualEmergency =
        [IncidentLayer.Individual, IncidentLayer.Emergency];
    private static readonly IncidentLayer[] EmergencyOnly = [IncidentLayer.Emergency];
    private static readonly IncidentLayer[] CatastropheEmergency =
        [IncidentLayer.Catastrophe, IncidentLayer.Emergency];
    private static readonly IncidentLayer[] AllLayers =
        [IncidentLayer.Individual, IncidentLayer.Family,
         IncidentLayer.Emergency, IncidentLayer.Catastrophe];

    public static IReadOnlyList<IncidentTypeDefinition> All { get; } =
    [
        // ---- Layer 1 — Individual ----
        new(IncidentEventType.LonelinessCompany, IncidentLayer.Individual,
            "Soledad / compañía", IndividualOnly,
            [
                Choice("contactMode", "Si acepta visita o llamada", "visit", "call", "either"),
                Choice("desiredFrequency", "Frecuencia deseada",
                    "once", "weekly", "several_times_week", "daily"),
                Text("mobilityNotes", "Movilidad"),
            ],
            [NeedType.Presence, NeedType.Accompaniment]),
        new(IncidentEventType.EmotionalDistressSignal, IncidentLayer.Individual,
            // Emergency joins the attending layers only when the
            // risk flag is true (CareCase.AttendingLayers).
            "Señal de malestar emocional", IndividualOnly,
            [
                // The monitor reports evidence or a signal, never a
                // diagnosis or an evaluation: they are not a
                // psychologist or psychiatrist (Arlex, 2026-12-31).
                Text("observedSignal",
                    "Señal o evidencia observada, sin diagnóstico", required: true),
                Bool("riskToSelfOrOthers",
                    "Riesgo para sí o para terceros", required: true),
                Bool("hasProfessionalSupport", "Tiene apoyo profesional"),
                Text("whatPersonAsks", "Qué pide la persona"),
            ],
            [NeedType.Presence, NeedType.Accompaniment]),
        new(IncidentEventType.FoodWater, IncidentLayer.Individual,
            "Comida / agua", IndividualOnly,
            [
                Text("dietaryRestrictions", "Restricciones alimentarias conocidas"),
                Text("neededBy", "Hora en que se necesita"),
            ],
            [NeedType.Food, NeedType.Water, NeedType.Transport]),
        new(IncidentEventType.ShelterClothingHygiene, IncidentLayer.Individual,
            "Abrigo / ropa / higiene", IndividualOnly,
            [
                Text("approxSizes", "Tallas aproximadas"),
                Bool("needsShower", "Necesita ducha"),
            ],
            [NeedType.Blanket, NeedType.Clothing, NeedType.Hygiene, NeedType.Shower]),
        new(IncidentEventType.SleepShelter, IncidentLayer.Individual,
            "Dormir / refugio", IndividualOnly,
            [
                Number("nights", "Noches"),
                Bool("acceptsInstitutionalResource", "Acepta recurso institucional"),
                Bool("hasPets", "Tiene mascotas"),
            ],
            [NeedType.Bed, NeedType.Shelter, NeedType.CoveredSpace]),
        new(IncidentEventType.HousingHabitat, IncidentLayer.Individual,
            "Vivienda / hábitat", IndividualEmergency,
            [
                Choice("housingSituation", "Situación",
                    "street", "substandard_housing", "eviction", "other"),
                Text("deadline", "Plazo"),
            ],
            [NeedType.Shelter, NeedType.CoveredSpace, NeedType.Accompaniment]),
        new(IncidentEventType.ElectricityCharging, IncidentLayer.Individual,
            "Electricidad / carga", IndividualOnly,
            [
                Choice("purpose", "Para qué", "phone", "medical_device", "other"),
            ],
            [NeedType.Electricity, NeedType.CoveredSpace]),
        new(IncidentEventType.Transport, IncidentLayer.Individual,
            "Transporte", IndividualOnly,
            [
                Text("destinationArea", "Zona de destino"),
                Text("mobilityNotes", "Movilidad"),
                Text("vehicleNeeded", "Vehículo necesario"),
            ],
            [NeedType.Transport]),
        new(IncidentEventType.AccompanimentToAppointment, IncidentLayer.Individual,
            "Acompañamiento a gestión", IndividualOnly,
            [
                Text("appointmentKind", "Qué gestión"),
                Text("appointmentDate", "Fecha"),
            ],
            [NeedType.Accompaniment]),
        new(IncidentEventType.HealthcareSupport, IncidentLayer.Individual,
            "Atención sanitaria", IndividualEmergency,
            [
                Text("describedSymptoms",
                    "Síntomas descritos por la persona, sin diagnóstico"),
                Bool("medicationInterrupted", "Medicación interrumpida"),
                Text("mobilityNotes", "Movilidad"),
            ],
            [NeedType.Healthcare, NeedType.Transport, NeedType.Accompaniment]),

        // ---- Layer 2 — Family / household ----
        new(IncidentEventType.HouseholdWithoutFood, IncidentLayer.Family,
            "Hogar sin comida", IndividualFamily,
            [
                Number("householdSize", "Personas en el hogar"),
                Bool("hasMinors", "Hay menores"),
                Number("daysOfMargin", "Días de margen"),
                Text("dietaryRestrictions", "Restricciones alimentarias"),
            ],
            [NeedType.Food, NeedType.Water, NeedType.Transport]),
        new(IncidentEventType.HouseholdEmergency, IncidentLayer.Family,
            "Emergencia en el hogar", IndividualFamily,
            [
                Choice("whatHappened", "Qué pasó",
                    "supply_cut", "serious_breakdown", "imminent_eviction", "other"),
                Text("deadline", "Plazo"),
                Bool("hasMinorsOrDependents", "Hay menores o dependientes"),
            ],
            [NeedType.Presence, NeedType.Accompaniment]),
        new(IncidentEventType.CohabitationDifficulties, IncidentLayer.Family,
            "Dificultades de convivencia", IndividualFamily,
            [
                Text("whatFamilyAsks", "Qué pide la familia"),
                Bool("riskToMinorsOrDependents",
                    "Riesgo para menores o dependientes"),
                Bool("acceptsMediation", "Aceptan mediación"),
            ],
            [NeedType.Accompaniment, NeedType.Presence]),
        new(IncidentEventType.ConflictWithThirdParty, IncidentLayer.Family,
            "Conflicto con tercero", IndividualFamily,
            [
                Choice("conflictKind", "Naturaleza",
                    "neighbour", "landlord", "administrative", "other"),
                Text("deadline", "Plazo"),
                Bool("openProcedure", "Procedimiento abierto"),
            ],
            [NeedType.Accompaniment]),
        new(IncidentEventType.CaregiverOverwhelmed, IncidentLayer.Family,
            "Cuidado de dependiente desbordado", IndividualFamily,
            [
                Text("whoCares", "Quién cuida"),
                Number("careHoursPerDay", "Horas de cuidado al día"),
                Text("reliefNeeded", "Respiro necesario"),
            ],
            [NeedType.Accompaniment, NeedType.Presence]),

        // ---- Layer 3 — Emergency and healthcare (incl. local
        // social services as network actors) ----
        new(IncidentEventType.InjuredOrUnconscious, IncidentLayer.Emergency,
            "Persona herida o inconsciente", EmergencyOnly,
            [
                Bool("conscious", "Está consciente", required: true),
                Bool("breathing", "Respira"),
                Bool("bleeding", "Sangra"),
            ],
            [NeedType.Healthcare, NeedType.Presence]),
        new(IncidentEventType.NonVitalHealthCrisis, IncidentLayer.Emergency,
            "Crisis sanitaria no vital", IndividualEmergency,
            [
                Text("describedSymptoms",
                    "Síntomas descritos por la persona, sin diagnóstico"),
                Bool("medicationInterrupted", "Medicación interrumpida"),
                Text("mobilityNotes", "Movilidad"),
            ],
            [NeedType.Healthcare, NeedType.Transport]),
        new(IncidentEventType.MentalHealthCrisisWithRisk, IncidentLayer.Emergency,
            "Crisis de salud mental con riesgo", EmergencyOnly,
            [
                Bool("immediateRisk", "Riesgo inmediato", required: true),
                Bool("isAlone", "Está sola"),
            ],
            [NeedType.Presence, NeedType.Healthcare]),
        new(IncidentEventType.ExtremeWeatherExposure, IncidentLayer.Emergency,
            "Riesgo por frío o calor extremo", IndividualEmergency,
            [
                Choice("exposureKind", "Frío o calor", "cold", "heat"),
                Number("hoursExposed", "Horas expuesta"),
                Text("visibleState", "Estado visible"),
                Bool("hasShelterOrWater", "Tiene abrigo o agua"),
            ],
            [NeedType.Blanket, NeedType.Water, NeedType.CoveredSpace, NeedType.Transport]),
        new(IncidentEventType.UrgentLocalSocialNeed, IncidentLayer.Emergency,
            "Necesidad social urgente local", IndividualEmergency,
            [
                Text("situation", "Situación"),
                Text("deadline", "Plazo"),
                Bool("alreadyAttendedByService",
                    "Ya atendida por algún servicio"),
            ],
            [NeedType.Presence, NeedType.Accompaniment]),
        new(IncidentEventType.MinorOrDependentAtRisk, IncidentLayer.Emergency,
            "Menor o dependiente en riesgo", EmergencyOnly,
            [
                Number("approxAge", "Edad aproximada"),
                Bool("responsibleAdultPresent", "Hay adulto responsable"),
            ],
            [NeedType.Presence]),

        // ---- Layer 4 — Catastrophe (incl. wars and conflicts,
        // Slice 5): a territory is struck, so the large emergency
        // services of that territory attend inside the network;
        // post-impact basic needs and reconstruction also open to
        // community layers at scale. Alert/prevention information
        // comes only from official sources, registered as external
        // alerts with source and territory.
        new(IncidentEventType.DisasterAlertPrevention, IncidentLayer.Catastrophe,
            "Alerta / prevención", CatastropheEmergency,
            [
                Text("phenomenon", "Fenómeno", required: true),
                Text("territory", "Territorio"),
                Text("window", "Ventana temporal"),
                // Prevention information only from official sources:
                // an alert without a source is not an alert.
                Text("officialSource", "Fuente oficial", required: true),
                Text("externalAlertReference",
                    "Referencia de la alerta externa registrada"),
            ],
            [NeedType.Presence]),
        new(IncidentEventType.ArmedConflictCollectiveViolence, IncidentLayer.Catastrophe,
            "Conflicto armado / violencia colectiva", CatastropheEmergency,
            [
                // Never positions of armed actors (ontology v0.2):
                // no variable exists to capture them, by design.
                Number("estimatedPeopleAffected", "Personas afectadas estimadas"),
                Text("dominantNeeds", "Necesidades dominantes"),
                Text("knownSafeRoutes", "Vías seguras conocidas"),
                Bool("volunteersSafeAndPermitted",
                    "Voluntarios seguros y permitidos en la zona"),
            ],
            [NeedType.Food, NeedType.Water, NeedType.Shelter, NeedType.Healthcare]),
        new(IncidentEventType.DisasterImpactOngoing, IncidentLayer.Catastrophe,
            "Impacto en curso", CatastropheEmergency,
            [
                Text("phenomenon", "Fenómeno", required: true),
                Number("estimatedPeopleAffected", "Personas afectadas estimadas"),
                Text("dominantNeeds", "Necesidades dominantes"),
                Text("knownCutRoutes", "Vías cortadas conocidas"),
                Bool("authorityPermitsVolunteers",
                    "La autoridad permite voluntarios en la zona"),
            ],
            [NeedType.Food, NeedType.Water, NeedType.Shelter, NeedType.Healthcare]),
        new(IncidentEventType.PostDisasterBasicNeeds, IncidentLayer.Catastrophe,
            "Post-impacto: necesidades básicas", AllLayers,
            [
                Text("dominantNeeds", "Necesidades dominantes por zona"),
                Bool("waterAvailable", "Hay agua en la zona"),
                Bool("electricityAvailable", "Hay electricidad en la zona"),
                Bool("communicationsAvailable", "Hay comunicaciones en la zona"),
            ],
            [NeedType.Water, NeedType.Food, NeedType.Shelter,
             NeedType.Electricity, NeedType.CoveredSpace]),
        new(IncidentEventType.PostDisasterReunification, IncidentLayer.Catastrophe,
            "Post-impacto: reunificación", CatastropheEmergency,
            [
                // Referral only: Eleos never publishes lists of
                // people and captures no names here.
                Text("referralService", "Servicio oficial de reunificación"),
                Bool("referralDone", "Derivación realizada"),
            ],
            [NeedType.Accompaniment]),
        new(IncidentEventType.PostDisasterReconstruction, IncidentLayer.Catastrophe,
            "Reconstrucción / hábitat", AllLayers,
            [
                Number("homesAffected", "Viviendas afectadas"),
                Text("deadline", "Plazo"),
                Text("materialsNeeded", "Materiales"),
            ],
            [NeedType.CoveredSpace]),
    ];

    private static readonly IReadOnlyDictionary<IncidentEventType, IncidentTypeDefinition> ByType =
        All.ToDictionary(d => d.Type);

    public static IncidentTypeDefinition Of(IncidentEventType type) => ByType[type];

    public static string LayerLabel(IncidentLayer layer) => layer switch
    {
        IncidentLayer.Individual => "Individuo",
        IncidentLayer.Family => "Familia / hogar",
        IncidentLayer.Emergency => "Emergencia y sanitaria",
        IncidentLayer.Catastrophe => "Catástrofe",
        _ => layer.ToString()
    };

    /// <summary>
    /// Default classification of a report made the old way, from its
    /// needs alone: current needs are layer Individual (ontology
    /// mapping table). Healthcare stays Individual here; it moves to
    /// layer 3 when the agent classifies an urgent health event.
    /// </summary>
    public static IncidentEventType InferFromNeeds(IEnumerable<NeedType> needs)
    {
        foreach (var need in needs)
        {
            return need switch
            {
                NeedType.Food or NeedType.Water => IncidentEventType.FoodWater,
                NeedType.Blanket or NeedType.Clothing or NeedType.Hygiene
                    or NeedType.Shower => IncidentEventType.ShelterClothingHygiene,
                NeedType.Bed or NeedType.Shelter or NeedType.CoveredSpace =>
                    IncidentEventType.SleepShelter,
                NeedType.Transport => IncidentEventType.Transport,
                NeedType.Presence =>
                    IncidentEventType.LonelinessCompany,
                NeedType.Accompaniment => IncidentEventType.AccompanimentToAppointment,
                NeedType.Healthcare => IncidentEventType.HealthcareSupport,
                NeedType.Electricity => IncidentEventType.ElectricityCharging,
                _ => IncidentEventType.FoodWater
            };
        }
        return IncidentEventType.FoodWater;
    }
}
