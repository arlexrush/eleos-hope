using System.ComponentModel;
using EleosHope.Application.Features.Situation;
using ModelContextProtocol.Server;

namespace EleosHope.McpTools.Tools;

/// <summary>
/// Situational room: the Administrator's configurable dashboard
/// (Arlex, 2026-12-20), generated through natural language — the
/// Administrator tells their agent what to see and the agent applies
/// it here: situational_room queries indicators with parameters,
/// configure_situational_dashboard persists cards/order/filters that
/// /sala renders. Administrator-only: handlers require
/// coordination:manage + the Administrator role.
/// </summary>
[McpServerToolType]
public sealed class SituationTools(
    SituationalRoomHandler situationalRoom,
    SituationalDashboardConfigHandler dashboardConfig)
{
    [McpServerTool(Name = "situational_room"), Description(
        "Administrator-only situational dashboard: the whole system — " +
        "live indicators (active cases by urgency, pending needs, " +
        "resources available, help on the way, volunteers on duty), " +
        "history by period, mobilisation (commitments, resources " +
        "mobilised by type and zone), impact by geographic zone, " +
        "aggregates per zone and map pins of every incident (exact " +
        "position) and located offer. Ask with parameters for the " +
        "indicators the Administrator wants. Requires " +
        "coordination:manage and the Administrator role; volunteers " +
        "cannot use it. Never relay exact positions beyond the " +
        "Administrator.")]
    public async Task<string> SituationalRoom(
        [Description("Scale: barrio (per zone) or ciudad (whole city). Empty = saved configuration.")]
        string? scale = null,
        [Description("Only this zone/barrio. Empty = saved configuration.")]
        string? zone = null,
        [Description("History period in days (1-365). Empty = saved configuration.")]
        int? periodDays = null,
        [Description("Only this resource type (e.g. Food). Empty = saved configuration.")]
        string? resourceType = null,
        [Description("Only this case urgency (Low/Medium/High/Critical). Empty = saved configuration.")]
        string? urgency = null,
        CancellationToken cancellationToken = default)
    {
        SituationScale? parsed = scale?.Trim().ToLowerInvariant() switch
        {
            "ciudad" or "city" => SituationScale.City,
            "barrio" or "neighborhood" => SituationScale.Neighborhood,
            _ => null
        };
        return ToolSupport.Ok(await situationalRoom.HandleAsync(
            new SituationalRoomQuery(parsed, zone, periodDays, resourceType, urgency),
            cancellationToken));
    }

    [McpServerTool(Name = "get_situational_dashboard_config"), Description(
        "Administrator-only: the persisted situational dashboard " +
        "configuration (cards and their order, scale, zone, period, " +
        "resource type, urgency) that /sala renders.")]
    public async Task<string> GetDashboardConfig(
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await dashboardConfig.GetAsync(cancellationToken));

    [McpServerTool(Name = "configure_situational_dashboard"), Description(
        "Administrator-only: persist the situational dashboard " +
        "configuration the Administrator asked for in natural " +
        "language — which cards, in which order, with which filters. " +
        "Cards: map, live, history, mobilization, impact, zones. " +
        "/sala then renders exactly that; the administrative report " +
        "stays always visible.")]
    public async Task<string> ConfigureDashboard(
        [Description("Comma-separated cards in order, e.g. live,map,impact. Empty keeps defaults.")]
        string? cards = null,
        [Description("Scale: barrio or ciudad.")]
        string scale = "barrio",
        [Description("Only this zone/barrio, or empty for all.")]
        string? zone = null,
        [Description("History period in days (1-365).")]
        int periodDays = 30,
        [Description("Only this resource type, or empty for all.")]
        string? resourceType = null,
        [Description("Only this case urgency, or empty for all.")]
        string? urgency = null,
        CancellationToken cancellationToken = default)
    {
        var cardList = string.IsNullOrWhiteSpace(cards)
            ? SituationalDashboardConfig.KnownCards
            : cards.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return ToolSupport.Ok(await dashboardConfig.ConfigureAsync(
            new SituationalDashboardConfig(
                cardList, scale, zone, periodDays, resourceType, urgency),
            cancellationToken));
    }
}
