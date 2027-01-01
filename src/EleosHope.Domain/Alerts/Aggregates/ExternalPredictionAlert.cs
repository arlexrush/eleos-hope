using EleosHope.Domain.Alerts.Enums;
using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Domain.Alerts.Aggregates;

/// <summary>
/// One external prediction/prevention alert registered in Eleos
/// (ontology Slice 5, Arlex 2027-01-01): a seismological,
/// climatological or civil-protection service warns of a phenomenon
/// over a territory, and Eleos records exactly what the source
/// said — source name and reference, phenomenon, headline,
/// severity as declared, validity window and territory. Eleos
/// never invents, re-scores or extends an alert: without a source
/// and a territory it does not enter, and the same source
/// reference registers once (dedupe in the application handler,
/// unique index in persistence).
/// </summary>
public sealed class ExternalPredictionAlert : AggregateRoot<Guid>
{
    private Territory? _territory = Territory.Empty;

    // For EF Core materialisation.
    private ExternalPredictionAlert() { }

    private ExternalPredictionAlert(
        Guid id, ExternalAlertSourceKind sourceKind, string sourceName,
        string externalReference, string phenomenon, string headline,
        string? guidance, ExternalAlertSeverity severity,
        Territory territory, DateTimeOffset issuedAt,
        DateTimeOffset? validFrom, DateTimeOffset? validUntil,
        Guid registeredByActorId, DateTimeOffset receivedAt) : base(id)
    {
        SourceKind = sourceKind;
        SourceName = sourceName;
        ExternalReference = externalReference;
        Phenomenon = phenomenon;
        Headline = headline;
        Guidance = guidance;
        Severity = severity;
        _territory = territory;
        // Normalize to UTC before persistence: non-UTC offsets
        // break timestamptz comparisons/imports (PR #67/#68).
        IssuedAt = issuedAt.ToUniversalTime();
        ValidFrom = validFrom?.ToUniversalTime();
        ValidUntil = validUntil?.ToUniversalTime();
        RegisteredByActorId = registeredByActorId;
        ReceivedAt = receivedAt.ToUniversalTime();
    }

    public ExternalAlertSourceKind SourceKind { get; private set; }
    /// <summary>Named source, e.g. the seismological or weather
    /// service that issued the alert. Part of the dedupe key.</summary>
    public string SourceName { get; private set; } = null!;
    /// <summary>The source's own identifier for this alert. Part of
    /// the dedupe key: re-importing the same alert registers once.</summary>
    public string ExternalReference { get; private set; } = null!;
    public string Phenomenon { get; private set; } = null!;
    public string Headline { get; private set; } = null!;
    /// <summary>Official guidance as published by the source, if any.</summary>
    public string? Guidance { get; private set; }
    public ExternalAlertSeverity Severity { get; private set; }
    /// <summary>Territory the alert covers, as data: country plus
    /// region, locality or postal code.</summary>
    public Territory Territory => _territory ?? Territory.Empty;
    /// <summary>When the source issued it (source clock, as data).</summary>
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset? ValidFrom { get; private set; }
    public DateTimeOffset? ValidUntil { get; private set; }
    public Guid RegisteredByActorId { get; private set; }
    /// <summary>Server clock when Eleos registered it.</summary>
    public DateTimeOffset ReceivedAt { get; private set; }

    public bool IsActiveAt(DateTimeOffset now) =>
        (ValidFrom is null || ValidFrom <= now)
        && (ValidUntil is null || ValidUntil >= now);

    public static Result<ExternalPredictionAlert> Register(
        ExternalAlertSourceKind sourceKind, string? sourceName,
        string? externalReference, string? phenomenon, string? headline,
        string? guidance, ExternalAlertSeverity severity,
        Territory territory, DateTimeOffset issuedAt,
        DateTimeOffset? validFrom, DateTimeOffset? validUntil,
        Guid registeredByActorId, DateTimeOffset receivedAt)
    {
        if (!Enum.IsDefined(sourceKind) || !Enum.IsDefined(severity))
            return Result.Failure<ExternalPredictionAlert>(new Error(
                "alert.kind", "Unknown alert source kind or severity."));
        var source = Clean(sourceName);
        var reference = Clean(externalReference);
        var phenomenonText = Clean(phenomenon);
        var headlineText = Clean(headline);
        if (source is null || reference is null
            || phenomenonText is null || headlineText is null)
            return Result.Failure<ExternalPredictionAlert>(new Error(
                "alert.source",
                "An external alert needs its source name, the source " +
                "reference, the phenomenon and the headline as " +
                "published; Eleos never invents an alert."));
        if (source.Length > 200 || reference.Length > 200
            || phenomenonText.Length > 200 || headlineText.Length > 500
            || guidance is { Length: > 2000 })
            return Result.Failure<ExternalPredictionAlert>(new Error(
                "alert.too_long", "Alert fields are too long."));
        if (territory.IsEmpty || territory.Country is null
            || (territory.Region is null && territory.Locality is null
                && territory.PostalCode is null))
            return Result.Failure<ExternalPredictionAlert>(new Error(
                "alert.territory",
                "An external alert names its territory: country plus " +
                "region, locality or postal code."));
        if (validFrom is { } from && validUntil is { } until && until < from)
            return Result.Failure<ExternalPredictionAlert>(new Error(
                "alert.window",
                "The alert validity window ends before it starts."));
        return Result.Success(new ExternalPredictionAlert(
            Guid.NewGuid(), sourceKind, source, reference,
            phenomenonText, headlineText, Clean(guidance), severity,
            territory, issuedAt, validFrom, validUntil,
            registeredByActorId, receivedAt));
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
