using System.ComponentModel;
using EleosHope.Application.Features.Identity;
using ModelContextProtocol.Server;

namespace EleosHope.McpTools.Tools;

/// <summary>
/// Who is authenticated in this session. The console header reads it
/// so the person always sees which Eleos account they are acting
/// with (Arlex, 2026-12-29).
/// </summary>
[McpServerToolType]
public sealed class IdentityTools(GetMyIdentityHandler getMyIdentity)
{
    [McpServerTool(Name = "get_my_identity"), Description(
        "Who is authenticated in this Eleos session: display name, " +
        "email of the Eleos account, attributes (monitor/proveedor, " +
        "administrador or eleos_coordinador when they apply), your own " +
        "providerId and provider profile status, and the server time. " +
        "Only ever your own session's identity. Read it " +
        "on connect and on every console refresh, and show name and " +
        "email always in the console header so your person never " +
        "acts believing they are another account.")]
    public async Task<string> GetMyIdentity(
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await getMyIdentity.HandleAsync(cancellationToken));
}
