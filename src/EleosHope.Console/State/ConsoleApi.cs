using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.JSInterop;

namespace EleosHope.Console.State;

/// <summary>
/// The console's only door to Eleos: the real /consola endpoints,
/// same origin, session/embed cookie attached by the browser.
/// Posts carry the antiforgery token the server painted into the
/// host page plus the X-Eleos-Console header the embed session
/// requires — exactly the contract the hand-written console used.
/// Every failure returns the server's human message; nothing is
/// simulated when Eleos does not answer.
/// </summary>
public sealed class ConsoleApi(HttpClient http, IJSRuntime js)
{
    private static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web);

    private ConsoleSession? _session;

    /// <summary>Reads the session facts from the host page meta
    /// tags once; identity is never polled afterwards.</summary>
    public async Task<ConsoleSession> SessionAsync()
    {
        if (_session is not null)
            return _session;
        var values = await js.InvokeAsync<string?[]>(
            "eleosConsola.sessionMeta");
        _session = new ConsoleSession(
            SignedIn: values.ElementAtOrDefault(0) == "1",
            DisplayName: NullIfEmpty(values.ElementAtOrDefault(1)),
            Email: NullIfEmpty(values.ElementAtOrDefault(2)),
            AntiforgeryToken: values.ElementAtOrDefault(3) ?? "",
            PassRejected: values.ElementAtOrDefault(4) == "1",
            Page: NullIfEmpty(values.ElementAtOrDefault(5)) ?? "consola",
            Role: NullIfEmpty(values.ElementAtOrDefault(6)),
            Resource: NullIfEmpty(values.ElementAtOrDefault(7)),
            Issuer: NullIfEmpty(values.ElementAtOrDefault(8)),
            JoinUrl: NullIfEmpty(values.ElementAtOrDefault(9)),
            Prompt: NullIfEmpty(values.ElementAtOrDefault(10)),
            ChatGptLink: NullIfEmpty(values.ElementAtOrDefault(11)),
            ClaudeLink: NullIfEmpty(values.ElementAtOrDefault(12)),
            ReturnUrl: NullIfEmpty(values.ElementAtOrDefault(13)),
            ClientId: NullIfEmpty(values.ElementAtOrDefault(14)),
            Scopes: NullIfEmpty(values.ElementAtOrDefault(15)),
            Suspended: values.ElementAtOrDefault(16) == "1",
            AuthorizeFields: ParseAuthorizeFields(
                values.ElementAtOrDefault(17)));
        return _session;
    }

    /// <summary>The authorize request fields travel as a JSON
    /// array of [name, value] pairs in one meta tag; a malformed
    /// value yields no fields and the consent form then posts
    /// only the decision, which the server rejects honestly
    /// instead of the component inventing parameters.</summary>
    private static List<AuthorizeField>? ParseAuthorizeFields(
        string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            var pairs = JsonSerializer.Deserialize<List<string[]>>(
                json, Json);
            return pairs?
                .Where(p => p.Length == 2)
                .Select(p => new AuthorizeField(p[0], p[1]))
                .ToList();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    public Task<(IncidentsResponse? Value, string? Error)> IncidentsAsync() =>
        GetAsync<IncidentsResponse>("/consola/datos");

    public Task<(CatalogResponse? Value, string? Error)> CatalogAsync(
        int page, (double Lat, double Lon)? coords) =>
        GetAsync<CatalogResponse>(WithCoords("/consola/recursos", page, coords));

    public Task<(ReportsResponse? Value, string? Error)> ReportsAsync(
        int page, (double Lat, double Lon)? coords) =>
        GetAsync<ReportsResponse>(WithCoords("/consola/reportes", page, coords));

    public Task<(RouteResponse? Value, string? Error)> RouteAsync(
        Guid commitmentId) =>
        GetAsync<RouteResponse>($"/consola/compromisos/{commitmentId}/ruta");

    /// <summary>Situational room data from the real
    /// /sala/datos endpoint; the server re-checks the
    /// Administrator role on every call, so a non-administrator
    /// session gets the server's human refusal, never data.</summary>
    public Task<(SituationRoomResponse? Value, string? Error)>
        SituationRoomAsync(string escala) =>
        GetAsync<SituationRoomResponse>(
            "/sala/datos?escala=" + Uri.EscapeDataString(escala));

    /// <summary>Accept/decline/departure/arrival: one real POST to
    /// the commitment endpoint; the server re-checks scope, role
    /// and ownership on every call.</summary>
    public async Task<string?> ActAsync(
        Guid commitmentId, string verb, object? body = null)
    {
        try
        {
            using var request = await PostAsync(
                $"/consola/compromisos/{commitmentId}/{verb}");
            if (body is not null)
                request.Content = JsonContent.Create(body, options: Json);
            using var response = await http.SendAsync(request);
            return response.IsSuccessStatusCode
                ? null
                : await ErrorMessageAsync(response);
        }
        catch (Exception ex) when (
            ex is HttpRequestException or TaskCanceledException)
        {
            // Timeout included (Copilot PR #86): a recoverable
            // failure with a human message, never an escaping
            // exception that leaves buttons disabled.
            return "Eleos no responde ahora. Inténtalo otra vez.";
        }
    }

    /// <summary>Uploads the resource photo of the provider's own
    /// offer card (resource only, no people, no plates).</summary>
    public async Task<string?> UploadOfferImageAsync(
        Guid offerId, Stream stream, string fileName, string contentType)
    {
        try
        {
            using var request = await PostAsync(
                $"/consola/recursos/{offerId}/imagen");
            var form = new MultipartFormDataContent();
            var file = new StreamContent(stream);
            file.Headers.ContentType =
                new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
            form.Add(file, "file", fileName);
            request.Content = form;
            using var response = await http.SendAsync(request);
            return response.IsSuccessStatusCode
                ? null
                : await ErrorMessageAsync(response);
        }
        catch (Exception ex) when (
            ex is HttpRequestException or TaskCanceledException)
        {
            // Timeout included (Copilot PR #86): a recoverable
            // failure with a human message, never an escaping
            // exception that leaves buttons disabled.
            return "Eleos no responde ahora. Inténtalo otra vez.";
        }
    }

    /// <summary>Consented position for distance ordering, asked
    /// only when the person taps the button; null when the device
    /// gives none — distance then stays honestly unknown.</summary>
    public async Task<(double Lat, double Lon)?> PositionAsync()
    {
        try
        {
            var values = await js.InvokeAsync<double[]?>(
                "eleosConsola.position");
            return values is { Length: 2 }
                ? (values[0], values[1])
                : null;
        }
        catch (JSException)
        {
            return null;
        }
    }

    /// <summary>What the person typed into the server-painted
    /// fallback join form while WebAssembly downloaded (v4.15,
    /// Copilot PR #92), captured by the browser bridge before
    /// Blazor replaced that form; empty when they typed
    /// nothing. FocusedId is the fallback field that had the
    /// focus, so the component can hand it back.</summary>
    public async Task<(string DisplayName, string Zone,
        string Organization, string FocusedId)> JoinDraftAsync()
    {
        try
        {
            var values = await js.InvokeAsync<string?[]>(
                "eleosConsola.joinDraft");
            return (values.ElementAtOrDefault(0) ?? "",
                values.ElementAtOrDefault(1) ?? "",
                values.ElementAtOrDefault(2) ?? "",
                values.ElementAtOrDefault(3) ?? "");
        }
        catch (JSException)
        {
            return ("", "", "", "");
        }
    }

    /// <summary>What the person typed into the server-painted
    /// fallback legacy-login form while WebAssembly downloaded
    /// (v4.18): only the email and which field had the focus.
    /// The password is never captured, never held by the bridge
    /// and never read by Blazor — it lives only in the real
    /// form field and posts directly to /account/login, so a
    /// password typed into the fallback is retyped after
    /// startup instead of being carried across.</summary>
    public async Task<(string Email, string FocusedId)>
        LoginDraftAsync()
    {
        try
        {
            var values = await js.InvokeAsync<string?[]>(
                "eleosConsola.loginDraft");
            return (values.ElementAtOrDefault(0) ?? "",
                values.ElementAtOrDefault(1) ?? "");
        }
        catch (JSException)
        {
            return ("", "");
        }
    }

    public async Task FocusIdAsync(string id)
    {
        try
        {
            await js.InvokeVoidAsync("eleosConsola.focusId", id);
        }
        catch (JSException)
        {
            // Field not rendered: nothing honest to do.
        }
    }

    public Task<bool> DocumentHiddenAsync() =>
        js.InvokeAsync<bool>("eleosConsola.hidden").AsTask();

    /// <summary>Copy the join prompt and open the agent in one
    /// user gesture (Muse and Gemini document no preloaded
    /// link); false when the clipboard refused, so the component
    /// can point at the prompt text instead of pretending.</summary>
    public async Task<bool> JoinAgentAsync(string url, string prompt)
    {
        try
        {
            return await js.InvokeAsync<bool>(
                "eleosConsola.joinAgent", url, prompt);
        }
        catch (JSException)
        {
            return false;
        }
    }

    public async Task<bool> CopyTextAsync(string text)
    {
        try
        {
            return await js.InvokeAsync<bool>(
                "eleosConsola.copyText", text);
        }
        catch (JSException)
        {
            return false;
        }
    }

    public async Task ScrollToIdAsync(string id)
    {
        try
        {
            await js.InvokeVoidAsync("eleosConsola.scrollToId", id);
        }
        catch (JSException)
        {
            // Anchor target missing: nothing honest to do.
        }
    }

    public async Task SelectPromptAsync()
    {
        try
        {
            await js.InvokeVoidAsync("eleosConsola.selectPrompt");
        }
        catch (JSException)
        {
            // Prompt textarea not rendered yet.
        }
    }

    public async Task<bool> ReducedMotionAsync()
    {
        try
        {
            return await js.InvokeAsync<bool>(
                "eleosConsola.reducedMotion");
        }
        catch (JSException)
        {
            return false;
        }
    }

    public async Task VideoPlayAsync(string id)
    {
        try
        {
            await js.InvokeVoidAsync("eleosConsola.videoPlay", id);
        }
        catch (JSException)
        {
            // Controls remain; the flow guide keeps working.
        }
    }

    public async Task<bool> VideoToggleAsync(string id)
    {
        try
        {
            return await js.InvokeAsync<bool>(
                "eleosConsola.videoToggle", id);
        }
        catch (JSException)
        {
            return false;
        }
    }

    private static string WithCoords(
        string url, int page, (double Lat, double Lon)? coords)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var result = $"{url}?pagina={page}";
        if (coords is { } c)
            result += string.Create(inv, $"&lat={c.Lat}&lon={c.Lon}");
        return result;
    }

    private async Task<(T? Value, string? Error)> GetAsync<T>(string url)
    {
        try
        {
            using var response = await http.GetAsync(url);
            if (!response.IsSuccessStatusCode)
                return (default, await ErrorMessageAsync(response));
            var value = await response.Content
                .ReadFromJsonAsync<T>(Json);
            return (value, value is null ? "Eleos no responde ahora." : null);
        }
        catch (Exception ex) when (ex is HttpRequestException
            or JsonException or TaskCanceledException)
        {
            // Timeout included (Copilot PR #86): the silent poll
            // keeps its last real state and keeps polling.
            return (default, "Eleos no responde ahora.");
        }
    }

    private async Task<HttpRequestMessage> PostAsync(string url)
    {
        var session = await SessionAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.TryAddWithoutValidation(
            "RequestVerificationToken", session.AntiforgeryToken);
        request.Headers.TryAddWithoutValidation("X-Eleos-Console", "1");
        return request;
    }

    private static async Task<string> ErrorMessageAsync(
        HttpResponseMessage response)
    {
        try
        {
            var error = await response.Content
                .ReadFromJsonAsync<ApiError>(Json);
            if (!string.IsNullOrWhiteSpace(error?.Message))
                return error.Message;
        }
        catch (Exception ex) when (ex is JsonException
            or HttpRequestException or TaskCanceledException)
        {
            // Fall through to the honest generic message.
        }
        return "Eleos no pudo hacerlo. Inténtalo otra vez.";
    }
}
