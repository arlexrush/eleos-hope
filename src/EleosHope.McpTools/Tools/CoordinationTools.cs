using System.ComponentModel;
using EleosHope.Application.Features.Coordination;
using ModelContextProtocol.Server;

namespace EleosHope.McpTools.Tools;

/// <summary>Commitment tools: reserve (coordinator) and respond (provider).</summary>
[McpServerToolType]
public sealed class CoordinationTools(
    ReserveResourceHandler reserveResource,
    AcceptCommitmentHandler acceptCommitment,
    DeclineInvitationHandler declineInvitation)
{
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
        "The response confirms the logistics operation (legs and deadlines) to relay.")]
    public async Task<string> AcceptCommitment(
        [Description("Commitment id.")] Guid commitmentId,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await acceptCommitment.HandleAsync(
            new AcceptCommitmentCommand(commitmentId), cancellationToken));

    [McpServerTool(Name = "decline_invitation"), Description(
        "Decline a commitment proposed to your provider profile; reserved capacity is released.")]
    public async Task<string> DeclineInvitation(
        [Description("Commitment id.")] Guid commitmentId,
        CancellationToken cancellationToken = default) =>
        ToolSupport.Ok(await declineInvitation.HandleAsync(
            new DeclineInvitationCommand(commitmentId), cancellationToken));
}
