using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Alerts.Aggregates;
using EleosHope.Domain.Alerts.Enums;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Features.Catastrophe;

/// <summary>
/// Catastrophe layer, prediction input (ontology Slice 5, Arlex
/// 2027-01-01): external alerts from seismological, climatological
/// and civil-protection sources enter Eleos as data with source,
/// reference and territory — registered by Eleos_Coordinador/
/// Administrator or by a verified institutional actor of that
/// territory, or imported through the
/// <see cref="IPredictionAlertSource"/> port when a feed adapter is
/// connected. Eleos never invents, re-scores or extends an alert,
/// and the same source reference registers once.
/// </summary>
public sealed record ExternalAlertView(
    Guid AlertId,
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
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ValidUntil,
    bool Active,
    /// <summary>True when this source reference was already
    /// registered and nothing new was created.</summary>
    bool Duplicate = false);

public static class ExternalAlertViews
{
    public static ExternalAlertView Of(
        ExternalPredictionAlert alert, DateTimeOffset now,
        bool duplicate = false) => new(
        alert.Id, alert.SourceKind, alert.SourceName,
        alert.ExternalReference, alert.Phenomenon, alert.Headline,
        alert.Guidance, alert.Severity,
        alert.Territory.Country, alert.Territory.Region,
        alert.Territory.Locality, alert.Territory.PostalCode,
        alert.IssuedAt, alert.ValidFrom, alert.ValidUntil,
        alert.IsActiveAt(now), duplicate);
}

public sealed record RegisterExternalAlertCommand(ExternalAlertInput Alert);

public sealed class RegisterExternalAlertHandler(
    IExternalPredictionAlertRepository alerts,
    IProviderRepository providers,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<ExternalAlertView>> HandleAsync(
        RegisterExternalAlertCommand command,
        CancellationToken cancellationToken = default)
    {
        var input = command.Alert;
        var territory = Territory.Create(
            input.TerritoryCountry, input.TerritoryRegion,
            input.TerritoryLocality, input.TerritoryPostalCode);
        if (territory.IsFailure)
            return Result.Failure<ExternalAlertView>(territory.Error);

        // Who may register an official alert: Eleos_Coordinador/
        // Administrator (coordination mandate), or a verified
        // institutional actor attending Catastrophe whose territory
        // covers the alert's. A volunteer never registers an
        // official alert in a source's name.
        if (!Authorization.IsEleosCoordinadorOrAdmin(current))
        {
            var authorized = Authorization.Require(
                current, Scopes.CapacityPublish,
                ActorRole.Provider, ActorRole.Monitor);
            if (authorized.IsFailure)
                return Result.Failure<ExternalAlertView>(authorized.Error);
            var provider = await providers.GetByActorIdAsync(
                current.ActorId, cancellationToken);
            if (provider is null || !provider.IsVerifiedInstitution
                || !provider.EffectiveAttendingLayers.Contains(
                    IncidentLayer.Catastrophe)
                || !provider.Territory.StrictlyCovers(territory.Value))
                return Result.Failure<ExternalAlertView>(
                    ApplicationErrors.Forbidden(
                        "Only Eleos_Coordinador/Administrator or a " +
                        "verified institutional actor of the alert " +
                        "territory attending the Catastrophe layer " +
                        "registers an external alert."));
        }
        else
        {
            var authorized = Authorization.Require(
                current, Scopes.CoordinationManage,
                ActorRole.EleosCoordinador, ActorRole.Administrator);
            if (authorized.IsFailure)
                return Result.Failure<ExternalAlertView>(authorized.Error);
        }

        return await ExternalAlertRegistration.RegisterAsync(
            alerts, unitOfWork, clock, current.ActorId, input,
            territory.Value, cancellationToken);
    }
}

public sealed record ListExternalAlertsQuery(
    string? TerritoryCountry = null,
    string? TerritoryRegion = null,
    string? TerritoryLocality = null,
    string? TerritoryPostalCode = null,
    bool ActiveOnly = true);

public sealed class ListExternalAlertsHandler(
    IExternalPredictionAlertRepository alerts,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<IReadOnlyList<ExternalAlertView>>> HandleAsync(
        ListExternalAlertsQuery query,
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReport,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<IReadOnlyList<ExternalAlertView>>(
                authorized.Error);
        var territory = Territory.Create(
            query.TerritoryCountry, query.TerritoryRegion,
            query.TerritoryLocality, query.TerritoryPostalCode);
        if (territory.IsFailure)
            return Result.Failure<IReadOnlyList<ExternalAlertView>>(
                territory.Error);
        var now = clock.UtcNow;
        var found = await alerts.ListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<ExternalAlertView>>(found
            // Listing is a partial search, not authorization
            // (Copilot review, PR #73): a region-only query
            // finds an alert that also names its locality,
            // while a conflicting locality (Benimàmet against
            // a Valencia alert) still excludes it. Registering
            // an alert keeps StrictlyCovers above.
            .Where(a => territory.Value.IsEmpty
                || a.Territory.MatchesPartialQuery(territory.Value))
            .Where(a => !query.ActiveOnly || a.IsActiveAt(now))
            .OrderByDescending(a => a.Severity)
            .ThenByDescending(a => a.IssuedAt)
            .Select(a => ExternalAlertViews.Of(a, now))
            .ToList());
    }
}

/// <summary>
/// Imports whatever the connected prediction sources currently
/// publish. With no adapter registered for a territory this
/// honestly imports nothing — a simulated feed would be exactly
/// the invention anti-simulation forbids.
/// </summary>
public sealed record ImportExternalAlertsResponse(
    IReadOnlyList<string> ConnectedSources,
    int Registered,
    int Duplicates,
    int Rejected);

public sealed class ImportExternalAlertsHandler(
    IEnumerable<IPredictionAlertSource> sources,
    IExternalPredictionAlertRepository alerts,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentActor current)
{
    public async Task<Result<ImportExternalAlertsResponse>> HandleAsync(
        CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(
            current, Scopes.CoordinationManage,
            ActorRole.EleosCoordinador, ActorRole.Administrator);
        if (authorized.IsFailure)
            return Result.Failure<ImportExternalAlertsResponse>(
                authorized.Error);
        var connected = sources.ToList();
        var batch = new List<(ExternalAlertInput Input, Territory Territory)>();
        var rejected = 0;
        foreach (var source in connected)
        {
            foreach (var input in await source.FetchCurrentAlertsAsync(
                         cancellationToken))
            {
                var territory = Territory.Create(
                    input.TerritoryCountry, input.TerritoryRegion,
                    input.TerritoryLocality, input.TerritoryPostalCode);
                if (territory.IsFailure)
                    rejected++;
                else
                    batch.Add((input, territory.Value));
            }
        }
        // The registration gate is held across the whole batch
        // and its SaveChanges: releasing it before persisting
        // let a concurrent registration miss the unsaved alert
        // and fail on the unique index (Copilot review, PR #70).
        var (registered, duplicates, batchRejected) =
            await ExternalAlertRegistration.RegisterBatchAsync(
                alerts, unitOfWork, clock, current.ActorId, batch,
                cancellationToken);
        return Result.Success(new ImportExternalAlertsResponse(
            connected.Select(s => s.SourceName).ToList(),
            registered, duplicates, rejected + batchRejected));
    }
}

internal static class ExternalAlertRegistration
{
    // Serializes check-then-register in-process so concurrent
    // duplicates return the standing record instead of failing on
    // the unique index (Copilot review, PR #67/#68).
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<Result<ExternalAlertView>> RegisterAsync(
        IExternalPredictionAlertRepository alerts,
        IUnitOfWork unitOfWork,
        IClock clock,
        Guid registeredByActorId,
        ExternalAlertInput input,
        Territory territory,
        CancellationToken cancellationToken,
        bool save = true)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            return await RegisterCoreAsync(
                alerts, unitOfWork, clock, registeredByActorId, input,
                territory, cancellationToken, save);
        }
        finally
        {
            Gate.Release();
        }
    }

    public static async Task<(int Registered, int Duplicates, int Rejected)>
        RegisterBatchAsync(
            IExternalPredictionAlertRepository alerts,
            IUnitOfWork unitOfWork,
            IClock clock,
            Guid registeredByActorId,
            IReadOnlyList<(ExternalAlertInput Input, Territory Territory)> batch,
            CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var registered = 0;
            var duplicates = 0;
            var rejected = 0;
            // Unsaved adds are invisible to the repository query,
            // so duplicates inside the batch dedupe here too.
            var seen = new HashSet<(string, string)>();
            foreach (var (input, territory) in batch)
            {
                // The key is marked seen only after a successful
                // registration or a confirmed duplicate (Copilot
                // review, PR #73): a rejected entry (blank
                // headline, say) must not suppress a valid
                // later entry with the same source/reference.
                (string, string)? key =
                    !string.IsNullOrWhiteSpace(input.SourceName)
                    && !string.IsNullOrWhiteSpace(input.ExternalReference)
                        ? (input.SourceName.Trim(),
                            input.ExternalReference.Trim())
                        : null;
                if (key is { } seenKey && seen.Contains(seenKey))
                {
                    duplicates++;
                    continue;
                }
                var result = await RegisterCoreAsync(
                    alerts, unitOfWork, clock, registeredByActorId,
                    input, territory, cancellationToken, save: false);
                if (result.IsFailure)
                {
                    rejected++;
                    continue;
                }
                if (key is { } registeredKey)
                    seen.Add(registeredKey);
                if (result.Value.Duplicate)
                    duplicates++;
                else
                    registered++;
            }
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return (registered, duplicates, rejected);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task<Result<ExternalAlertView>> RegisterCoreAsync(
        IExternalPredictionAlertRepository alerts,
        IUnitOfWork unitOfWork,
        IClock clock,
        Guid registeredByActorId,
        ExternalAlertInput input,
        Territory territory,
        CancellationToken cancellationToken,
        bool save)
    {
        var now = clock.UtcNow.ToUniversalTime();
        // Dedupe by source and reference: re-importing or
        // re-registering the same published alert returns the
        // standing record and creates nothing.
        if (!string.IsNullOrWhiteSpace(input.SourceName)
            && !string.IsNullOrWhiteSpace(input.ExternalReference))
        {
            var existing = await alerts.GetBySourceReferenceAsync(
                input.SourceName.Trim(), input.ExternalReference.Trim(),
                cancellationToken);
            if (existing is not null)
                return Result.Success(
                    ExternalAlertViews.Of(existing, now, duplicate: true));
        }
        var registered = ExternalPredictionAlert.Register(
            input.SourceKind, input.SourceName, input.ExternalReference,
            input.Phenomenon, input.Headline, input.Guidance,
            input.Severity, territory, input.IssuedAt,
            input.ValidFrom, input.ValidUntil,
            registeredByActorId, now);
        if (registered.IsFailure)
            return Result.Failure<ExternalAlertView>(registered.Error);
        await alerts.AddAsync(registered.Value, cancellationToken);
        if (save)
            await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success(ExternalAlertViews.Of(registered.Value, now));
    }
}
