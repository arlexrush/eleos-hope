namespace EleosHope.Domain.Cases.Enums;

/// <summary>
/// Ontology layer of an incident (docs/ontologia-incidencias.md v0.2,
/// Arlex 2026-12-31). The layer declares who the incident is reported
/// to: nearby people with minimal resources (Individual), the
/// household/community (Family), official local services including
/// social services (Emergency), or the large emergency services of a
/// territory (Catastrophe). Layers are incorporated by slices; the
/// model carries all four from the start so it never has to be
/// rebuilt. Scope is worldwide: territory, language and official
/// services are data, not code.
/// </summary>
public enum IncidentLayer
{
    Individual,
    Family,
    Emergency,
    Catastrophe
}
