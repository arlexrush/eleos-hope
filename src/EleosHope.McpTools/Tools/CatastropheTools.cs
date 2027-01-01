using System.ComponentModel;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Catastrophe;
using EleosHope.Domain.Alerts.Enums;
using ModelContextProtocol.Server;

namespace EleosHope.McpTools.Tools;

/// <summary>
/// Catastrophe layer tools (ontology Slice 5): external
/// prediction/prevention alerts as data with source and territory.
/// Thin wrappers over Application handlers.
/// </summary>
[McpServerToolType]
public sealed class CatastropheTools(
    RegisterExternalAlertHandler registerExternalAlert,
    ListExternalAlertsHandler listExternalAlerts,
    ImportExternalAlertsHandler importExternalAlerts)
{
    [McpServerTool(Name = "register_external_alert"), Description(
        "Register an external prediction/prevention alert exactly as " +
        "its official source published it (ontology Slice 5): " +
        "seismological, climatological or civil-protection source " +
        "name and reference, phenomenon, headline, severity as " +
        "declared, territory and validity window. Only " +
        "Eleos_Coordinador/Administrator or a verified institutional " +
        "actor of that territory attending Catastrophe may register; " +
        "a volunteer never registers an official alert in a source's " +
        "name. Eleos never invents, re-scores or extends an alert; " +
        "the same source and reference registers once (duplicate=true " +
        "returns the standing record).")]
    public async Task<string> RegisterExternalAlert(
        [Description("Source kind: Seismological, Climatological, CivilProtection or OtherOfficial.")]
        string sourceKind,
        [Description("Named source that issued the alert, exactly as published.")]
        string sourceName,
        [Description("The source's own identifier for this alert.")]
        string externalReference,
        [Description("Phenomenon as published, e.g. 'DANA / lluvias torrenciales'.")]
        string phenomenon,
        [Description("Headline as published by the source.")]
        string headline,
        [Description("Severity as declared by the source: Information, Watch, Warning or Critical.")]
        string severity,
        [Description("Territory country the alert covers.")]
        string territoryCountry,
        [Description("When the source issued it (ISO 8601).")]
        DateTimeOffset issuedAt,
        [Description("Official guidance as published, if any.")]
        string? guidance = null,
        [Description("Territory region/province, if that is the coverage level.")]
        string? territoryRegion = null,
        [Description("Territory locality/municipality, if that is the coverage level.")]
        string? territoryLocality = null,
        [Description("Territory postal code or prefix covered.")]
        string? territoryPostalCode = null,
        [Description("Validity start (ISO 8601), if published.")]
        DateTimeOffset? validFrom = null,
        [Description("Validity end (ISO 8601), if published.")]
        DateTimeOffset? validUntil = null,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await registerExternalAlert.HandleAsync(
            new RegisterExternalAlertCommand(new ExternalAlertInput(
                ToolSupport.ParseEnum<ExternalAlertSourceKind>(
                    sourceKind, "source kind"),
                sourceName, externalReference, phenomenon, headline,
                guidance,
                ToolSupport.ParseEnum<ExternalAlertSeverity>(
                    severity, "severity"),
                territoryCountry, territoryRegion, territoryLocality,
                territoryPostalCode, issuedAt, validFrom, validUntil)),
            cancellationToken));

    [McpServerTool(Name = "list_external_alerts"), Description(
        "List registered external prediction/prevention alerts, " +
        "active ones by default, optionally for one territory. " +
        "This is a partial territory search: a region-only query " +
        "may return an alert naming only a locality inside it, so " +
        "a result does not necessarily cover the whole territory " +
        "asked. Each result keeps its own real territorial scope; " +
        "read that territory before claiming any coverage. Check " +
        "this before reporting DisasterAlertPrevention and relay " +
        "only what the source published — source, headline, " +
        "severity, territory and window; never invent or extend " +
        "an alert, and say honestly when no alert is registered " +
        "for the territory.")]
    public async Task<string> ListExternalAlerts(
        [Description("Territory country to ask for, when known.")]
        string? territoryCountry = null,
        [Description("Territory region/province, when known.")]
        string? territoryRegion = null,
        [Description("Territory locality/municipality, when known.")]
        string? territoryLocality = null,
        [Description("Territory postal code, when known.")]
        string? territoryPostalCode = null,
        [Description("Only alerts inside their validity window (default true).")]
        bool activeOnly = true,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await listExternalAlerts.HandleAsync(
            new ListExternalAlertsQuery(
                territoryCountry, territoryRegion, territoryLocality,
                territoryPostalCode, activeOnly),
            cancellationToken));

    [McpServerTool(Name = "import_external_alerts"), Description(
        "Eleos_Coordinador/Administrator only: import whatever the " +
        "connected prediction sources (seismological, climatological, " +
        "civil protection) currently publish, deduped by source and " +
        "reference. With no source adapter connected for a territory " +
        "this honestly imports nothing and names no source: Eleos " +
        "never simulates a feed.")]
    public async Task<string> ImportExternalAlerts(
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await importExternalAlerts.HandleAsync(
            cancellationToken));
}
