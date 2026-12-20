using System.ComponentModel;
using EleosHope.Application.Features.Presence;
using ModelContextProtocol.Server;

namespace EleosHope.McpTools.Tools;

/// <summary>
/// On-duty geolocation. Sharing is the person's choice, never the
/// agent's: only with their explicit yes, only while on duty, and it
/// expires on its own. Exact positions are visible only to
/// Eleos_Coordinador for coordination; never relay another volunteer's
/// exact position to your person.
/// </summary>
[McpServerToolType]
public sealed class PresenceTools(
    UpdateMyLocationHandler updateMyLocation,
    StopSharingLocationHandler stopSharingLocation,
    ListOnDutyLocationsHandler listOnDutyLocations)
{
    [McpServerTool(Name = "update_my_location"), Description(
        "Share your person's exact position with Eleos while they are on " +
        "duty, so Eleos_Coordinador can coordinate help near them. ONLY " +
        "call this after the person explicitly said yes to sharing their " +
        "location now; never share without their explicit consent, never " +
        "in the background, and never outside their duty time. Coordinates " +
        "must come from the phone GPS/geolocation service when the report " +
        "is made from a mobile phone; never invent or estimate them. The share " +
        "expires on its own (default 2 hours) and the person can withdraw " +
        "it any time with stop_sharing_location. The exact position is " +
        "visible only to Eleos_Coordinador; public views aggregate by zone.")]
    public async Task<string> UpdateMyLocation(
        [Description("Latitude of the person's current position.")] double latitude,
        [Description("Longitude of the person's current position.")] double longitude,
        [Description("True only if the person explicitly consented to share their exact location now, while on duty.")] bool consent,
        [Description("Minutes until the share expires (5-720, default 120).")] int ttlMinutes = 120,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await updateMyLocation.HandleAsync(
            new UpdateMyLocationCommand(latitude, longitude, consent, ttlMinutes),
            cancellationToken));

    [McpServerTool(Name = "stop_sharing_location"), Description(
        "Stop sharing your person's exact position immediately and erase " +
        "it from Eleos. Call it the moment the person asks, or when their " +
        "duty ends, without needing any further confirmation.")]
    public async Task<string> StopSharingLocation(
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await stopSharingLocation.HandleAsync(cancellationToken));

    [McpServerTool(Name = "list_on_duty_locations"), Description(
        "Eleos_Coordinador only: exact positions of volunteers currently " +
        "on duty who consented to share, unexpired shares only. Never " +
        "expose another volunteer's exact position to your person.")]
    public async Task<string> ListOnDutyLocations(
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await listOnDutyLocations.HandleAsync(cancellationToken));
}
