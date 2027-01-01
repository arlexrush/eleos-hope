using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.Ontology;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Application.Features.Cases;

public sealed record ReportsCatalogQuery(
    int Page = 1,
    int PageSize = 12,
    double? Latitude = null,
    double? Longitude = null);

/// <summary>One emitted report card. Privacy (Arlex, 2026-12-31):
/// public area, needs, urgency and distance only — never the exact
/// point, never who reported it, never the affected people. The
/// exact meeting point arrives only after a provider accepts.</summary>
public sealed record ReportCatalogItem(
    Guid CaseId,
    string PublicArea,
    string Status,
    string Urgency,
    IReadOnlyList<string> Needs,
    double? DistanceKm,
    DateTimeOffset ReportedAt,
    bool IsMine,
    // Ontology classification (Slice 1): layer/type labels and the
    // language the incident was born in; still no exact point, no
    // reporter, no affected people.
    string LayerLabel = "Individuo",
    string EventTypeLabel = "Comida / agua",
    string Language = "es");

public sealed record ReportsCatalogResponse(
    int Page,
    int PageSize,
    int Total,
    int TotalPages,
    bool OrderedByDistance,
    IReadOnlyList<ReportCatalogItem> Items);

/// <summary>
/// Emitted reports ordered by distance in the Eleos-served console
/// (Arlex, 2026-12-31): open reports with needs still uncovered,
/// nearest first when a point is known (consented console
/// coordinates or on-duty position), most recent first otherwise,
/// saying so. Distance is computed server-side from the exact
/// location, which itself never leaves the server here.
/// </summary>
public sealed class ReportsCatalogHandler(
    ICareCaseRepository cases,
    IActorRepository actors,
    IClock clock,
    ICurrentActor current,
    IProviderRepository? providers = null)
{
    public async Task<Result<ReportsCatalogResponse>> HandleAsync(
        ReportsCatalogQuery query, CancellationToken cancellationToken = default)
    {
        var authorized = Authorization.Require(current, Scopes.CasesReadOwn,
            ActorRole.Monitor, ActorRole.Provider, ActorRole.EleosCoordinador);
        if (authorized.IsFailure)
            return Result.Failure<ReportsCatalogResponse>(authorized.Error);

        GeoPoint? point = null;
        if (query.Latitude is { } lat && query.Longitude is { } lon)
        {
            var created = GeoPoint.Create(lat, lon);
            if (created.IsFailure)
                return Result.Failure<ReportsCatalogResponse>(created.Error);
            point = created.Value;
        }
        else
        {
            var me = (await actors.ListOnDutyAsync(clock.UtcNow, cancellationToken))
                .FirstOrDefault(a => a.Id == current.ActorId);
            if (me?.DutyLatitude is { } dLat && me.DutyLongitude is { } dLon)
                point = GeoPoint.Create(dLat, dLon).Value;
        }

        // Layer visibility (ontology Slice 4): the Reportes page
        // shows an incident only to actors of the layers that
        // attend it and, for a declared territory, of its zone —
        // an emergency incident is not broadcast to every nearby
        // volunteer. The reporter always sees their own report;
        // Eleos_Coordinador/Administrator see the whole network.
        var myProvider = providers is null
            ? null
            : await providers.GetByActorIdAsync(current.ActorId, cancellationToken);
        var seeAll = Authorization.IsEleosCoordinadorOrAdmin(current);

        var items = new List<ReportCatalogItem>();
        foreach (var careCase in await cases.ListAllAsync(cancellationToken))
        {
            if (careCase.Status == CaseStatus.Closed)
                continue;
            if (!seeAll && !careCase.IsReporter(current.ActorId))
            {
                var visible = myProvider is not null
                    ? myProvider.CanAttend(careCase.EventType,
                        careCase.AttendingLayers(), careCase.Territory)
                    // No provider profile resolved (legacy callers):
                    // community layers only, never emergency.
                    : careCase.AttendingLayers().Any(layer =>
                        layer is IncidentLayer.Individual
                            or IncidentLayer.Family);
                if (!visible)
                    continue;
            }
            var remaining = careCase.RemainingNeeds();
            if (remaining.Count == 0)
                continue;
            items.Add(new ReportCatalogItem(
                careCase.Id,
                careCase.PublicLocation.Area,
                careCase.Status.ToString(),
                careCase.Urgency.Level.ToString(),
                remaining.Select(n => $"{n.Quantity} × {n.Type}").ToList(),
                point is null ? null : Math.Round(
                    GeoDistance.KilometresBetween(careCase.ExactLocation, point), 1),
                careCase.ReportedAt,
                careCase.IsReporter(current.ActorId),
                IncidentCatalog.LayerLabel(careCase.Layer),
                IncidentCatalog.Of(careCase.EventType).Label,
                careCase.Language));
        }

        var ordered = items
            .OrderBy(i => i.DistanceKm ?? double.MaxValue)
            .ThenByDescending(i => i.ReportedAt)
            .ToList();
        var pageSize = Math.Clamp(query.PageSize, 1, 24);
        var totalPages = Math.Max(1, (int)Math.Ceiling(ordered.Count / (double)pageSize));
        var page = Math.Clamp(query.Page, 1, totalPages);
        return Result.Success(new ReportsCatalogResponse(
            page, pageSize, ordered.Count, totalPages,
            point is not null,
            ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList()));
    }
}
