namespace EleosHope.Console.State;

public enum ConsoleView
{
    Consola,
    Recursos,
    Reportes
}

/// <summary>
/// App-wide reactive state of the console (Arlex, 2027-01-01:
/// «gestiona el estado para que cada componente reaccione según
/// cambie el estado del componente y el estado general de la
/// app»). This store owns the session, the current view, the
/// incidents in course and the two catalogue pages; every change
/// raises <see cref="Changed"/> and each subscribed component
/// re-renders itself — Blazor diffs the DOM, so updates stay
/// silent: no page repaint, no scroll jump, no focus theft, and a
/// failed poll keeps the last real state and says so. Component
/// state (accept form, busy buttons, map route) lives in the
/// components themselves.
/// </summary>
public sealed class ConsoleState(ConsoleApi api)
{
    public event Action? Changed;

    public ConsoleSession? Session { get; private set; }
    public ConsoleView View { get; private set; } = ConsoleView.Consola;

    public IReadOnlyList<Incident> Incidents { get; private set; } = [];
    public string IncidentsStatus { get; private set; } =
        "Cargando tu ayuda en curso…";
    private bool _incidentsLoaded;

    public CatalogResponse? Catalog { get; private set; }
    public string CatalogStatus { get; private set; } =
        "Cargando recursos…";
    public ReportsResponse? Reports { get; private set; }
    public string ReportsStatus { get; private set; } =
        "Cargando reportes…";

    private (double Lat, double Lon)? _coords;
    private bool _catalogLoaded;
    private bool _reportsLoaded;

    /// <summary>Situational room (Administrator only, v4.18):
    /// the last real /sala/datos answer and its geographic
    /// scale. A failed refresh keeps the last real room and
    /// says so, like the console poll.</summary>
    public SituationRoomResponse? Room { get; private set; }
    public string RoomStatus { get; private set; } =
        "Cargando indicadores…";
    public string RoomScale { get; private set; } = "barrio";
    private bool _roomLoaded;
    // Request generation (Copilot PR #96): scale buttons and
    // the 30 s poll can overlap; only the newest request may
    // commit, an older answer arriving late is discarded.
    private int _roomRequestGeneration;

    private void Notify() => Changed?.Invoke();

    public async Task InitializeAsync()
    {
        Session = await api.SessionAsync();
        Notify();
        // The landing and join pages share this state but never
        // load console data: incidents belong to /consola alone,
        // room data to /sala alone (and only the Administrator
        // host paints that page; the endpoint re-checks).
        if (Session.SignedIn && Session.Page == "consola")
            await RefreshIncidentsAsync();
        if (Session.SignedIn && Session.Page == "sala")
            await RefreshRoomAsync();
    }

    public async Task ShowViewAsync(ConsoleView view)
    {
        if (View == view)
            return;
        View = view;
        Notify();
        // Catalogue pages load lazily on first visit, like before.
        if (view == ConsoleView.Recursos && !_catalogLoaded)
            await LoadCatalogAsync(1);
        if (view == ConsoleView.Reportes && !_reportsLoaded)
            await LoadReportsAsync(1);
    }

    /// <summary>Silent poll of the flow in course. Identical data
    /// does not notify, so nothing re-renders for nothing.</summary>
    public async Task RefreshIncidentsAsync()
    {
        var (value, error) = await api.IncidentsAsync();
        if (value is null)
        {
            IncidentsStatus = _incidentsLoaded
                ? "Eleos no responde ahora; se muestra el último estado real."
                : error ?? "Eleos no responde ahora.";
            Notify();
            return;
        }
        var incidents = value.Active
            .Concat(value.AwaitingConfirmation).ToList();
        var status = incidents.Count == 0
            ? "Sin ayuda en curso. Dile a tu agente qué reportar u ofrecer, por chat o por voz."
            : "Ayuda en curso: el flujo avanza con el estado real de Eleos.";
        _incidentsLoaded = true;
        if (status == IncidentsStatus && SameIncidents(incidents))
            return;
        Incidents = incidents;
        IncidentsStatus = status;
        Notify();
    }

    private bool SameIncidents(List<Incident> next)
    {
        if (next.Count != Incidents.Count)
            return false;
        // Records compare by value, lists inside do not: compare
        // the fields the card actually paints.
        return next.Zip(Incidents).All(pair =>
            pair.First.CaseId == pair.Second.CaseId
            && pair.First.PublicArea == pair.Second.PublicArea
            && pair.First.MyRole == pair.Second.MyRole
            && pair.First.DeliveryPoint == pair.Second.DeliveryPoint
            && pair.First.Resources.SequenceEqual(pair.Second.Resources)
            && (pair.First.Variables ?? []).SequenceEqual(
                pair.Second.Variables ?? []));
    }

    public async Task LoadCatalogAsync(int page)
    {
        var (value, error) = await api.CatalogAsync(page, _coords);
        _catalogLoaded = true;
        if (value is null)
        {
            CatalogStatus = error ?? "Eleos no responde ahora.";
        }
        else
        {
            Catalog = value;
            CatalogStatus = value.Total == 0
                ? "Todavía no hay recursos disponibles."
                : $"{value.Total} recursos disponibles" +
                  (value.OrderedByDistance
                      ? ", ordenados por distancia."
                      : ", del más reciente al más antiguo.");
        }
        Notify();
    }

    public async Task LoadReportsAsync(int page)
    {
        var (value, error) = await api.ReportsAsync(page, _coords);
        _reportsLoaded = true;
        if (value is null)
        {
            ReportsStatus = error ?? "Eleos no responde ahora.";
        }
        else
        {
            Reports = value;
            ReportsStatus = value.Total == 0
                ? "No hay reportes abiertos con necesidades sin cubrir."
                : $"{value.Total} reportes emitidos" +
                  (value.OrderedByDistance
                      ? ", ordenados por distancia."
                      : ", del más reciente al más antiguo.") +
                  " El punto exacto solo se muestra tras aceptar.";
        }
        Notify();
    }

    /// <summary>Distance ordering only with the person's consent,
    /// asked at tap time; without a position the order stays
    /// most-recent-first and the status line says so.</summary>
    public async Task OrderByDistanceAsync()
    {
        _coords = await api.PositionAsync();
        if (View == ConsoleView.Recursos)
            await LoadCatalogAsync(1);
        else if (View == ConsoleView.Reportes)
            await LoadReportsAsync(1);
    }

    /// <summary>One real commitment action; on success the flow
    /// refreshes from the server, on failure the server's human
    /// message goes back to the component that asked.</summary>
    public async Task<string?> ActAsync(
        Guid commitmentId, string verb, object? body = null)
    {
        var error = await api.ActAsync(commitmentId, verb, body);
        if (error is null)
            await RefreshIncidentsAsync();
        return error;
    }

    /// <summary>One real /sala/datos load at the chosen scale;
    /// identical data does not notify, a failure keeps the last
    /// real room and says so. Overlapping loads (scale buttons
    /// and the silent poll) carry a generation: a stale answer
    /// that lands after a newer request started is discarded
    /// whole — data, status and loaded flag — so the room
    /// never shows barrio under a ciudad button, nor an older
    /// snapshot over newer indicators (Copilot PR #96).</summary>
    public async Task RefreshRoomAsync(string? escala = null)
    {
        if (escala is not null)
            RoomScale = escala;
        var generation = ++_roomRequestGeneration;
        var requestedScale = RoomScale;
        var (value, error) = await api.SituationRoomAsync(requestedScale);
        if (generation != _roomRequestGeneration)
            return;
        if (value is null)
        {
            RoomStatus = _roomLoaded
                ? "Sin conexión con Eleos ahora mismo; se muestra el último estado real, reintentando…"
                : error ?? "Eleos no responde ahora.";
            Notify();
            return;
        }
        _roomLoaded = true;
        var status = "Actualizado " +
            value.GeneratedAt.ToLocalTime().ToString("HH:mm:ss") +
            " · indicadores en vivo, se refresca solo cada 30 segundos";
        if (status == RoomStatus && Room is not null
            && value.GeneratedAt == Room.GeneratedAt)
            return;
        Room = value;
        RoomStatus = status;
        Notify();
    }

    public async Task<string?> UploadOfferImageAsync(
        Guid offerId, Stream stream, string fileName, string contentType)
    {
        var error = await api.UploadOfferImageAsync(
            offerId, stream, fileName, contentType);
        if (error is null && Catalog is not null)
            await LoadCatalogAsync(Catalog.Page);
        return error;
    }
}
