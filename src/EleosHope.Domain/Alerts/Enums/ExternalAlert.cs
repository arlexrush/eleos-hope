namespace EleosHope.Domain.Alerts.Enums;

/// <summary>
/// Kind of external source an alert comes from (ontology Slice 5,
/// Arlex 2027-01-01): the catastrophe layer connects to prediction
/// and prevention services — seismological, climatological and
/// civil-protection — so Eleos anticipates and does not only
/// respond. The alert is data with a named source and territory,
/// never an Eleos invention.
/// </summary>
public enum ExternalAlertSourceKind
{
    Seismological,
    Climatological,
    CivilProtection,
    OtherOfficial
}

/// <summary>Severity as declared by the source; Eleos records it,
/// never re-scores it.</summary>
public enum ExternalAlertSeverity
{
    Information,
    Watch,
    Warning,
    Critical
}
