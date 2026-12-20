using System.ComponentModel;
using EleosHope.Application.Features.Situation;
using ModelContextProtocol.Server;

namespace EleosHope.McpTools.Tools;

/// <summary>
/// Situational room: the open aggregate by geographic scale. Counts
/// only — never names, identities or exact positions — so agents can
/// show their person where help is needed and where it already moves.
/// </summary>
[McpServerToolType]
public sealed class SituationTools(SituationalRoomHandler situationalRoom)
{
    [McpServerTool(Name = "situational_room"), Description(
        "Aggregated situational room by geographic scale (barrio or ciudad): " +
        "active cases by urgency and need, resources available by type, " +
        "commitments on the way and volunteers on duty, per zone. Counts " +
        "only: no names, no identities, no exact positions; zones with " +
        "fewer than 3 active cases have their case numbers suppressed so " +
        "nobody can be singled out. Use it to raise awareness and call " +
        "your person to action where help is missing.")]
    public async Task<string> SituationalRoom(
        [Description("Scale: barrio (per zone) or ciudad (whole city).")]
        string scale = "barrio",
        CancellationToken cancellationToken = default)
    {
        var parsed = scale.Trim().ToLowerInvariant() switch
        {
            "ciudad" or "city" => SituationScale.City,
            _ => SituationScale.Neighborhood
        };
        return ToolSupport.Ok(await situationalRoom.HandleAsync(
            new SituationalRoomQuery(parsed), cancellationToken));
    }
}
