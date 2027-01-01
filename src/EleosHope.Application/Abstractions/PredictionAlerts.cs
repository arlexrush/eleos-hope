using EleosHope.Domain.Alerts.Enums;

namespace EleosHope.Application.Abstractions;

/// <summary>
/// One alert as an external prediction source publishes it
/// (ontology Slice 5): seismological, climatological or
/// civil-protection data with its source, reference and territory.
/// Adapters translate a real feed into this shape; Eleos records
/// what the source said and invents nothing.
/// </summary>
public sealed record ExternalAlertInput(
    ExternalAlertSourceKind SourceKind,
    string SourceName,
    string ExternalReference,
    string Phenomenon,
    string Headline,
    string? Guidance,
    ExternalAlertSeverity Severity,
    string? TerritoryCountry,
    string? TerritoryRegion,
    string? TerritoryLocality,
    string? TerritoryPostalCode,
    DateTimeOffset IssuedAt,
    DateTimeOffset? ValidFrom = null,
    DateTimeOffset? ValidUntil = null);

/// <summary>
/// Input port for prediction/prevention feeds (ontology Slice 5,
/// Arlex 2027-01-01). A future adapter per territory — the
/// seismological service, the weather service, civil protection —
/// implements this port and returns the alerts its source
/// currently publishes; the import handler registers them with
/// dedupe by source and reference. No adapter is registered yet:
/// with no source connected, import honestly registers nothing
/// instead of simulating a feed.
/// </summary>
public interface IPredictionAlertSource
{
    /// <summary>Human name of the connected source, for reporting.</summary>
    string SourceName { get; }

    Task<IReadOnlyList<ExternalAlertInput>> FetchCurrentAlertsAsync(
        CancellationToken cancellationToken = default);
}
