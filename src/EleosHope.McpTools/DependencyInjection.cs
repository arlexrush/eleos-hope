using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.AspNetCore;

namespace EleosHope.McpTools;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the MCP server over stateless Streamable HTTP (SDK 2.x).
    /// Authentication/authorization stay in the Api host: MapMcp is protected
    /// there and every handler re-checks scope, role and ownership.
    /// </summary>
    public static IServiceCollection AddEleosMcpTools(this IServiceCollection services)
    {
        services
            .AddMcpServer()
            .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
            .WithToolsFromAssembly(typeof(DependencyInjection).Assembly);
        return services;
    }
}
