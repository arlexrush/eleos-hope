namespace EleosHope.Console.State;

/// <summary>Session and page facts the server paints into the
/// host page meta tags (identity bound to the mandate owner, read
/// once, never polled): which page this host is (consola, inicio,
/// unirse, estado, registro), signed in or not, display name,
/// email, the antiforgery token for posts, whether a one-time
/// embed pass was rejected, and the page facts the landing and
/// join components render (role, MCP resource, issuer, join URL,
/// join prompt, preloaded agent links, sanitized return URL).
/// No credential ever reaches the client.</summary>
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
    string? ReturnUrl = null);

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
