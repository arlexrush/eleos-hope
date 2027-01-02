using System.ComponentModel;
using EleosHope.Application.Features.Coordination;
using EleosHope.Domain.Providers.Enums;
using ModelContextProtocol.Server;

namespace EleosHope.McpTools.Tools;

/// <summary>Commitment tools: reserve (coordinator) and respond (provider).</summary>
[McpServerToolType]
public sealed class CoordinationTools(
    CoordinateCaseHandler coordinateCase,
    ReserveResourceHandler reserveResource,
    AcceptCommitmentHandler acceptCommitment,
    DeclineInvitationHandler declineInvitation,
    ConfirmResourceDepartureHandler confirmDeparture,
    ConfirmResourceArrivalHandler confirmArrival)
{
    [McpServerTool(Name = "coordinate_case"), Description(
        "Eleos_Coordinador: mobilise a case's remaining needs in geographic ETA waves " +
        "(Arlex, 2026-12-21). Viable offers are ordered by estimated arrival; only the " +
        "nearest wave (default ETA <= 30 min) is proposed, only enough to cover the " +
        "need — never everybody at once. On decline, expiry or partial acceptance the " +
        "next wave (45, 60, 90, 120 min, then no cap) enters automatically via the " +
        "Worker, so no incident is left without the nearest viable provider, however " +
        "far. The response carries the human coverage state to relay (searching near, " +
        "expanding search, nearest provider at X estimated minutes, or no viable " +
        "provider yet). Coordination also runs automatically when a case is reported.")]
    public async Task<string> CoordinateCase(
        [Description("Case id.")] Guid caseId,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await coordinateCase.HandleAsync(
            new CoordinateCaseCommand(caseId), cancellationToken));

    [McpServerTool(Name = "reserve_resource"), Description(
        "Eleos_Coordinador: reserve provider capacity for a case and propose the commitment with " +
        "its logistics legs (who does what, by when). The provider still has to accept; " +
        "capacity is released if they decline or the commitment expires. The response " +
        "carries the logistics confirmation with the proposed legs.")]
    public async Task<string> ReserveResource(
        [Description("Case id.")] Guid caseId,
        [Description("Provider id owning the offer.")] Guid providerId,
        [Description("Capacity offer id from find_resources.")] Guid offerId,
        [Description("Units to reserve.")] int quantity,
        [Description("Logistics legs of the commitment.")] CommitmentLegDto[] legs,
        [Description("When the proposal expires (ISO 8601).")] DateTimeOffset expiresAt,
        CancellationToken cancellationToken = default)
    {
        var command = new ReserveResourceCommand(
            caseId, providerId, offerId, quantity,
            legs.Select(l => new CommitmentLegInput(l.OwnerActorId, l.Description, l.DueAt)).ToList(),
            expiresAt);
        return ToolSupport.Ok(await reserveResource.HandleAsync(command, cancellationToken));
    }

    [McpServerTool(Name = "accept_commitment"), Description(
        "Accept a commitment proposed to your provider profile before it expires. " +
        "The response confirms the logistics operation (legs and deadlines) to relay " +
        "and, only now that your person accepted, deliveryPoint: the exact meeting " +
        "point of the reporting monitor (latitude/longitude) where the resource must " +
        "be brought. It does not identify the person affected. Share it only with " +
        "whoever carries the resource, never publish it. Before accepting, ask " +
        "your person for the precise pickup address of the resources and the " +
        "vehicle that will carry them, and pass both: the map route is drawn " +
        "by vehicle for monitor and provider, never public. " +
        "Daily per-person resource limits also bind acceptance " +
        "(food 3, water 3, blanket/clothing/hygiene 1 each, bed or " +
        "shelter 1 combined, times the people in the report): past " +
        "the limit Eleos blocks the acceptance, withdraws the " +
        "proposal, releases its capacity and says so plainly; " +
        "relay that, never retry around it.")]
    public async Task<string> AcceptCommitment(
        [Description("Commitment id.")] Guid commitmentId,
        [Description("Precise pickup address of the resources, declared by the provider on accepting.")] string? pickupAddress = null,
        [Description("Pickup latitude, if known.")] double? pickupLatitude = null,
        [Description("Pickup longitude, if known.")] double? pickupLongitude = null,
        [Description("Vehicle: OnFoot, Bicycle, Scooter, Motorcycle, Car or Van (bicycle/scooter ride cycleways, motorcycle/car/van the carriageway).")] string? vehicle = null,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await acceptCommitment.HandleAsync(
            new AcceptCommitmentCommand(commitmentId, pickupAddress,
                pickupLatitude, pickupLongitude,
                vehicle is null ? null
                    : ToolSupport.ParseEnum<TransportMode>(vehicle, "vehicle")),
            cancellationToken));

    [McpServerTool(Name = "confirm_resource_departure"), Description(
        "Provider only: confirm through your agent that the resource of an accepted " +
        "commitment has left towards the incident (Arlex, 2026-12-29). The reporting " +
        "monitor is notified (inbox, email/Telegram). Idempotent: confirming again " +
        "changes nothing and notifies nobody again.")]
    public async Task<string> ConfirmResourceDeparture(
        [Description("Commitment id.")] Guid commitmentId,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await confirmDeparture.HandleAsync(
            new ConfirmResourceDepartureCommand(commitmentId), cancellationToken));

    [McpServerTool(Name = "confirm_resource_arrival"), Description(
        "Reporting monitor only: confirm through your agent that the resource of an " +
        "accepted commitment arrived at the incident (Arlex, 2026-12-29). The provider " +
        "is notified (inbox, email/Telegram). Idempotent: confirming again changes " +
        "nothing and notifies nobody again. The incident stays on the console one " +
        "day after the arrival.")]
    public async Task<string> ConfirmResourceArrival(
        [Description("Commitment id.")] Guid commitmentId,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await confirmArrival.HandleAsync(
            new ConfirmResourceArrivalCommand(commitmentId), cancellationToken));

    [McpServerTool(Name = "decline_invitation"), Description(
        "Decline a commitment proposed to your provider profile; reserved capacity is released.")]
    public async Task<string> DeclineInvitation(
        [Description("Commitment id.")] Guid commitmentId,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await declineInvitation.HandleAsync(
            new DeclineInvitationCommand(commitmentId), cancellationToken));
}
