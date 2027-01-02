namespace EleosHope.Console.State;

/// <summary>Session and page facts the server paints into the
/// host page meta tags (identity bound to the mandate owner, read
/// once, never polled): which page this host is (consola, inicio,
/// unirse, estado, registro, entrar, autorizar, agente-dueno,
/// agente-registro, sala, sala-sin-permiso), signed in or not,
/// display name, email, the antiforgery token for posts, whether
/// a one-time embed pass was rejected, and the page facts the
/// components render (role, MCP resource, issuer, join URL, join
/// prompt, preloaded agent links, sanitized return URL, and for
/// the OAuth consent the client id, requested scopes, suspended
/// flag and the authorize request fields the real form posts
/// back). No credential ever reaches the client: the legacy
/// login password is typed into the real form and posted
/// directly, never read by Blazor state.</summary>
public sealed record ConsoleSession(
    bool SignedIn,
    string? DisplayName,
    string? Email,
    string AntiforgeryToken,
    bool PassRejected,
    string Page = "consola",
    string? Role = null,
    string? Resource = null,
    string? Issuer = null,
    string? JoinUrl = null,
    string? Prompt = null,
    string? ChatGptLink = null,
    string? ClaudeLink = null,
    string? ReturnUrl = null,
    string? ClientId = null,
    string? Scopes = null,
    bool Suspended = false,
    List<AuthorizeField>? AuthorizeFields = null);

/// <summary>One field of the OAuth authorize request, painted by
/// the server so the consent component renders it back as a
/// hidden input of the real form posting to /connect/authorize,
/// exactly as the hand-written page did. These are the request's
/// own public parameters (client_id, redirect_uri, scope, state,
/// code_challenge…), never a credential.</summary>
public sealed record AuthorizeField(string Name, string Value);

/// <summary>JSON shapes of the real /consola endpoints, mirrored
/// field by field. Enums travel as their server names; labels the
/// server sends (layer, event type, variables) are shown as sent,
/// never invented client-side.</summary>
public sealed record IncidentsResponse(
    DateTimeOffset ListedAt,
    List<Incident> Active,
    List<Incident> AwaitingConfirmation);

public sealed record Incident(
    Guid CaseId,
    string PublicArea,
    string CaseStatus,
    string Section,
    string MyRole,
    DateTimeOffset ReportedAt,
    DateTimeOffset? VisibleUntil,
    List<IncidentResource> Resources,
    DeliveryPoint? DeliveryPoint,
    string Layer,
    string EventType,
    string LayerLabel,
    string EventTypeLabel,
    string Language,
    List<IncidentVariable>? Variables);

public sealed record IncidentResource(
    Guid CommitmentId,
    string Status,
    string HumanState,
    int ReservedQuantity,
    string? ProviderName,
    DateTimeOffset? DepartureConfirmedAt,
    DateTimeOffset? ArrivalConfirmedAt,
    bool AwaitingMyConfirmation,
    string? Resource,
    string? OriginName,
    string? OriginAddress,
    double? OriginLatitude,
    double? OriginLongitude,
    bool IsMine,
    DateTimeOffset? ExpiresAt,
    string? Vehicle);

public sealed record DeliveryPoint(
    double Latitude,
    double Longitude,
    string PublicArea,
    string Instructions);

public sealed record IncidentVariable(
    string Key,
    string Label,
    string Kind,
    string DisplayValue);

public sealed record CatalogResponse(
    int Page,
    int PageSize,
    int Total,
    int TotalPages,
    bool OrderedByDistance,
    List<CatalogItem> Items);

public sealed record CatalogItem(
    Guid OfferId,
    string ProviderName,
    string Resource,
    string? Title,
    string? Description,
    string? ImageKey,
    int Available,
    double? DistanceKm,
    DateTimeOffset ExpiresAt,
    bool IsMine);

public sealed record ReportsResponse(
    int Page,
    int PageSize,
    int Total,
    int TotalPages,
    bool OrderedByDistance,
    List<ReportItem> Items);

public sealed record ReportItem(
    Guid CaseId,
    string PublicArea,
    string Status,
    string Urgency,
    List<string> Needs,
    double? DistanceKm,
    DateTimeOffset ReportedAt,
    bool IsMine,
    string LayerLabel,
    string EventTypeLabel,
    string Language);

/// <summary>Real route by vehicle from
/// /consola/compromisos/{id}/ruta; Available=false is the honest
/// degradation (orientative line), never invented streets.</summary>
public sealed record RouteResponse(
    bool Available,
    string? Reason,
    string? Profile,
    List<double[]>? Geometry,
    double? DistanceMeters,
    double? DurationSeconds,
    string? Attribution);

public sealed record ApiError(string? Error, string? Message);

/// <summary>JSON shape of the real /sala/datos endpoint
/// (Administrator only, enforced server-side on every call),
/// mirrored field by field. The schematic pin map projects the
/// exact positions the server sends; no external tiles, no
/// invented geography.</summary>
public sealed record SituationRoomResponse(
    DateTimeOffset GeneratedAt,
    string Scale,
    List<SituationZone> Zones,
    List<SituationPin> Pins,
    SituationDashboard Dashboard);

public sealed record SituationCount(string Kind, int Count);

public sealed record SituationZone(
    string Zone,
    int? ActiveCases,
    bool CasesSuppressed,
    List<SituationCount> CasesByUrgency,
    List<SituationCount> Needs,
    List<SituationCount> ResourcesAvailable,
    int CommitmentsOnTheWay,
    int VolunteersOnDuty);

public sealed record SituationPin(
    string Kind,
    Guid Id,
    double Latitude,
    double Longitude,
    string Zone,
    string? Urgency,
    string? Status,
    List<SituationCount> Needs,
    string? Resource,
    int? Quantity,
    string? Provider,
    string? Address);

public sealed record SituationDashboard(
    SituationDashboardConfig Config,
    DashboardLive Live,
    DashboardHistory History,
    DashboardMobilization Mobilization,
    List<DashboardZoneImpact> ImpactByZone);

public sealed record SituationDashboardConfig(
    List<string> Cards,
    string Scale,
    string? Zone,
    int PeriodDays,
    string? ResourceType,
    string? Urgency);

public sealed record DashboardLive(
    int ActiveCases,
    List<SituationCount> CasesByUrgency,
    List<SituationCount> PendingNeeds,
    List<SituationCount> ResourcesAvailable,
    int CommitmentsOnTheWay,
    int VolunteersOnDuty);

public sealed record DashboardHistoryBucket(
    string Period, int Reported, int Closed);

public sealed record DashboardHistory(
    int PeriodDays,
    int ReportedInPeriod,
    int ClosedInPeriod,
    int ClosedTotal,
    List<DashboardHistoryBucket> Buckets,
    string ResponseTimesNote);

public sealed record DashboardMobilization(
    List<SituationCount> CommitmentsByStatus,
    int AcceptedOrCompleted,
    int Completed,
    double? AcceptanceRate,
    List<SituationCount> ResourcesMobilizedByType,
    List<SituationCount> ResourcesMobilizedByZone);

public sealed record DashboardZoneImpact(
    string Zone,
    int CasesTotal,
    int CasesActive,
    int CasesClosed,
    double? ResolvedShare,
    int CommitmentsAcceptedOrCompleted,
    int ResourcesMobilized,
    int ResourcesAvailable,
    int VolunteersOnDuty);

/// <summary>Human labels for resource/need/vehicle names the
/// server sends as enum names. Unknown names fall back to a
/// neutral word, never to a guess.</summary>
public static class Labels
{
    private static readonly Dictionary<string, string> Resources = new()
    {
        ["Food"] = "comida", ["Water"] = "agua", ["Blanket"] = "manta",
        ["Clothing"] = "ropa", ["Hygiene"] = "higiene",
        ["HygieneKit"] = "kit de higiene", ["Shower"] = "ducha",
        ["Bed"] = "cama", ["Shelter"] = "refugio",
        ["ShelterPlace"] = "plaza de albergue",
        ["Transport"] = "transporte",
        ["VolunteerPair"] = "pareja voluntaria",
        ["Accompaniment"] = "acompañamiento",
        ["Healthcare"] = "atención sanitaria",
        ["CoveredSpace"] = "espacio cubierto",
        ["Electricity"] = "electricidad", ["Presence"] = "presencia",
        ["Other"] = "recurso"
    };

    private static readonly Dictionary<string, string> Vehicles = new()
    {
        ["OnFoot"] = "a pie", ["Bicycle"] = "en bicicleta",
        ["Scooter"] = "en patinete", ["Motorcycle"] = "en moto",
        ["Car"] = "en coche", ["Van"] = "en furgoneta"
    };

    public static string Resource(string? name) =>
        name is not null && Resources.TryGetValue(name, out var label)
            ? label : "recurso";

    public static string Vehicle(string? name) =>
        name is not null && Vehicles.TryGetValue(name, out var label)
            ? label : "";

    private static readonly Dictionary<string, string> Urgencies = new()
    {
        ["Low"] = "urgencia baja", ["Medium"] = "urgencia media",
        ["High"] = "urgencia alta", ["Critical"] = "urgencia crítica"
    };

    public static string Urgency(string? name) =>
        name is not null && Urgencies.TryGetValue(name, out var label)
            ? label : name ?? "";

    private static readonly Dictionary<string, string> CommitmentStatuses = new()
    {
        ["Proposed"] = "propuestos", ["Accepted"] = "aceptados",
        ["DepartureConfirmed"] = "salida confirmada",
        ["ArrivalConfirmed"] = "llegada confirmada",
        ["Declined"] = "rechazados", ["Expired"] = "caducados",
        ["Completed"] = "completados"
    };

    /// <summary>Label of one counted kind in the situational
    /// room: resource, urgency or commitment status, whichever
    /// the server named; an unknown kind is shown as sent,
    /// never guessed. Zone names are not kinds and pass through
    /// untouched.</summary>
    public static string CountKind(string kind)
    {
        if (Resources.TryGetValue(kind, out var resource))
            return Capitalize(resource);
        if (Urgencies.TryGetValue(kind, out var urgency))
            return Capitalize(urgency);
        if (CommitmentStatuses.TryGetValue(kind, out var status))
            return Capitalize(status);
        return kind;
    }

    private static string Capitalize(string text) =>
        text.Length == 0 ? text
            : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>Report needs travel as "cantidad × Tipo"; only the
    /// type name is translated, the quantity is the server's.</summary>
    public static string Need(string need)
    {
        var parts = need.Split(" × ");
        return parts.Length == 2
            ? parts[0] + " × " + Resource(parts[1])
            : need;
    }
}
