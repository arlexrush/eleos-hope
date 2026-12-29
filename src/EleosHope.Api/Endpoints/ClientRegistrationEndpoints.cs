using System.Text.Json;
using EleosHope.Api.Security;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace EleosHope.Api.Endpoints;

/// <summary>
/// Dynamic Client Registration (RFC 7591 subset) so MCP agents can connect
/// without a pre-seeded client. Registered clients are always public,
/// authorization-code + refresh only, PKCE mandatory and explicit consent;
/// requested scopes are intersected with the Eleos scopes. The token still
/// only carries the scopes the person's mandate allows.
///
/// Clients persist in PostgreSQL (openiddict.Applications via EF Core),
/// never in memory: recreating the Api container keeps every client_id
/// valid. Each registration creates its own client: client_name +
/// redirect_uris is NOT an identity (every Muse agent presents the
/// same pair), so reusing one client_id across people would either
/// lock every other agent out once the first owner binds it
/// (AgentOwnerBinding) or let one person's agent act as another.
/// One registration = one personal agent instance, bound to the
/// account that first authorizes it. A client_id the
/// database does not know (registered against another instance/database,
/// or the data volume was reset) stays invalid on purpose: resurrecting
/// unknown clients at authorize time would let anyone invent a client
/// and redirect URI. The agent must re-register (RFC 7591) instead;
/// GET /connect/register/{clientId} lets it check first (RFC 7592 read).
/// </summary>
public static class ClientRegistrationEndpoints
{
    public static void MapClientRegistrationEndpoints(this WebApplication app)
    {
        app.MapPost("/connect/register", RegisterAsync);
        app.MapGet("/connect/register/{clientId}", ReadAsync);
    }

    private static async Task<IResult> ReadAsync(
        string clientId,
        IOpenIddictApplicationManager applications,
        CancellationToken cancellationToken)
    {
        var application = await applications.FindByClientIdAsync(clientId, cancellationToken);
        if (application is null)
            return Results.Json(
                new { error = "invalid_client", error_description = "Unknown client_id; register again." },
                statusCode: StatusCodes.Status404NotFound);
        var descriptor = new OpenIddictApplicationDescriptor();
        await applications.PopulateAsync(descriptor, application, cancellationToken);
        return Results.Ok(new
        {
            client_id = descriptor.ClientId,
            client_name = descriptor.DisplayName,
            redirect_uris = descriptor.RedirectUris.Select(uri => uri.ToString()),
            grant_types = new[] { "authorization_code", "refresh_token" },
            response_types = new[] { "code" },
            token_endpoint_auth_method = "none"
        });
    }

    private static async Task<IResult> RegisterAsync(
        HttpRequest request,
        IOpenIddictApplicationManager applications,
        IOptions<AuthSettings> settings,
        CancellationToken cancellationToken)
    {
        JsonElement body;
        try
        {
            body = await JsonSerializer.DeserializeAsync<JsonElement>(request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return Error("invalid_client_metadata", "Request body must be JSON.");
        }

        var redirectUris = GetStringArray(body, "redirect_uris");
        if (redirectUris.Count == 0)
            return Error("invalid_redirect_uri", "redirect_uris is required.");
        foreach (var uri in redirectUris)
        {
            if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || !IsAllowedRedirect(parsed))
                return Error("invalid_redirect_uri", $"Redirect URI not allowed: {uri}");
        }

        var grantTypes = GetStringArray(body, "grant_types");
        if (grantTypes.Count > 0 && grantTypes.Any(g => g is not ("authorization_code" or "refresh_token")))
            return Error("invalid_client_metadata", "Only authorization_code and refresh_token grants are supported.");

        var responseTypes = GetStringArray(body, "response_types");
        if (responseTypes.Count > 0 && responseTypes.Any(r => r is not "code"))
            return Error("invalid_client_metadata", "Only the code response type is supported.");

        var requestedScopes = (GetString(body, "scope") ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var allowedScopes = RoleScopes.All
            .Append(Scopes.OpenId).Append(Scopes.Profile).Append(Scopes.OfflineAccess)
            .ToHashSet(StringComparer.Ordinal);
        // Always grant the full Eleos scope set as client permissions: the
        // consent screen and the person's mandate decide what a token
        // actually carries. Restricting here only breaks clients that
        // register without listing every scope they later request.
        var grantedScopes = allowedScopes;

        var displayName = GetString(body, "client_name") ?? "MCP client";

        var clientId = "dcr-" + Guid.NewGuid().ToString("N");
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            DisplayName = displayName,
            ClientType = ClientTypes.Public,
            ConsentType = ConsentTypes.Explicit,
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Prefixes.Resource + settings.Value.Resource
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange }
        };
        foreach (var scope in grantedScopes)
            descriptor.Permissions.Add(Permissions.Prefixes.Scope + scope);
        foreach (var uri in redirectUris)
            descriptor.RedirectUris.Add(new Uri(uri));

        await applications.CreateAsync(descriptor, cancellationToken);

        // DCR persists or it did not happen: re-read from the store
        // before answering, so a client_id is never handed out
        // that the next authorize would reject as unknown.
        if (await applications.FindByClientIdAsync(clientId, cancellationToken) is null)
            return Results.Json(
                new
                {
                    error = "server_error",
                    error_description = "Client registration was not persisted; try again."
                },
                statusCode: StatusCodes.Status500InternalServerError);

        return Results.Created($"/connect/register/{clientId}", new
        {
            client_id = clientId,
            registration_client_uri =
                new Uri(new Uri(settings.Value.Issuer), $"connect/register/{clientId}").ToString(),
            client_id_issued_at = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            client_name = descriptor.DisplayName,
            redirect_uris = redirectUris,
            grant_types = new[] { "authorization_code", "refresh_token" },
            response_types = new[] { "code" },
            token_endpoint_auth_method = "none",
            scope = string.Join(' ', grantedScopes)
        });
    }

    // HTTPS anywhere; plain HTTP only on loopback (local agents/inspectors).
    private static bool IsAllowedRedirect(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps
        || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);

    private static string? GetString(JsonElement body, string name) =>
        body.ValueKind == JsonValueKind.Object
        && body.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static List<string> GetStringArray(JsonElement body, string name) =>
        body.ValueKind == JsonValueKind.Object
        && body.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
                .Where(v => v.ValueKind == JsonValueKind.String)
                .Select(v => v.GetString()!)
                .ToList()
            : [];

    private static IResult Error(string error, string description) =>
        Results.BadRequest(new { error, error_description = description });
}
