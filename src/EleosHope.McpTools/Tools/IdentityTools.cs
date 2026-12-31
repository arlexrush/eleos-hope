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
public sealed class IdentityTools(
    GetMyIdentityHandler getMyIdentity,
    IssueConsoleEmbedPassHandler issueEmbedPass)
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

    [McpServerTool(Name = "get_console_embed_link"), Description(
        "One-time pass to present your person's Eleos console inside " +
        "your environment, with their session alive in the frame. " +
        "Returns a relative path (/consola?pase=…): prepend the Eleos " +
        "base URL from the console specification and embed that URL, " +
        "or give it as the «Mi consola» link. The pass expires in " +
        "minutes and redeems exactly once, tied to your owner's " +
        "mandate; never reuse it, never share it, and ask for a fresh " +
        "one each time you present the console. If your platform " +
        "cannot embed a URL, give the plain top-level console link " +
        "instead — the session lives there without a pass.")]
    public async Task<string> GetConsoleEmbedLink(
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await issueEmbedPass.HandleAsync(cancellationToken));
}
