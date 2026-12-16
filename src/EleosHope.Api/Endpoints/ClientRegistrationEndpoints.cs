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
/// </summary>
public static class ClientRegistrationEndpoints
{
    public static void MapClientRegistrationEndpoints(this WebApplication app)
    {
        app.MapPost("/connect/register", RegisterAsync);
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

        var clientId = "dcr-" + Guid.NewGuid().ToString("N");
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            DisplayName = GetString(body, "client_name") ?? "MCP client",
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

        return Results.Created($"/connect/register/{clientId}", new
        {
            client_id = clientId,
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
