using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Coordination.Enums;

namespace EleosHope.Application.Common;

/// <summary>
/// Logistics confirmation returned to the personal agent so it can tell
/// its person what help is coming, who brings it and when (Arlex,
/// 2026-12-17). Additive MCP contract: existing fields stay. Never
/// carries exact location or contact data of the person affected;
/// provider display names only, as the monitor already sees them in
/// find_resources.
/// </summary>
public sealed record LogisticsLegSummary(
    string Description, DateTimeOffset DueAt, LegStatus Status, Guid OwnerActorId);

public sealed record CommitmentSummary(
    Guid CommitmentId,
    CommitmentStatus Status,
    string? ProviderName,
    int ReservedQuantity,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<LogisticsLegSummary> Legs,
    // Departure/arrival confirmations per resource (Arlex, 2026-12-29).
    DateTimeOffset? DepartureConfirmedAt = null,
    DateTimeOffset? ArrivalConfirmedAt = null);

/// <param name="State">
/// received | awaiting_coordination | resources_proposed |
/// resources_confirmed | declined | closed.
/// </param>
public sealed record LogisticsConfirmation(
    string State,
    string Summary,
    IReadOnlyList<string> NextSteps,
    IReadOnlyList<CommitmentSummary> Commitments)
{
    public static CommitmentSummary Summarize(Commitment commitment, string? providerName) =>
        new(commitment.Id, commitment.Status, providerName,
            commitment.ReservedQuantity, commitment.ExpiresAt,
            commitment.Legs
                .Select(l => new LogisticsLegSummary(l.Description, l.DueAt, l.Status, l.OwnerActorId))
                .ToList(),
            commitment.DepartureConfirmedAt, commitment.ArrivalConfirmedAt);

    public static LogisticsConfirmation ForCase(
        bool closed, IReadOnlyList<CommitmentSummary> commitments)
    {
        if (closed)
            return new("closed", "Case closed.", [], commitments);
        if (commitments.Any(c => c.Status == CommitmentStatus.ArrivalConfirmed)
            && !commitments.Any(c => c.Status is CommitmentStatus.Accepted
                or CommitmentStatus.DepartureConfirmed or CommitmentStatus.Proposed))
            return new("resources_arrived",
                "Resources arrived: the monitor confirmed arrival. The incident stays visible one more day.",
                ["Thank the people involved and record the outcome with record_outcome when done."],
                commitments);
        if (commitments.Any(c => c.Status == CommitmentStatus.DepartureConfirmed))
            return new("resources_on_the_way",
                "Departure confirmed: resources are on their way. The reporting monitor confirms arrival when they get there.",
                ["Tell the person the help already left and is on its way.",
                 "Confirm arrival with confirm_resource_arrival when it arrives."],
                commitments);
        if (commitments.Any(c => c.Status == CommitmentStatus.Accepted))
            return new("resources_confirmed",
                "Resources confirmed: accepted commitments below say what arrives, who brings it and by when.",
                ["Tell the person what is coming and when, from the accepted legs.",
                 "Add observations with add_observation if the situation changes."],
                commitments);
        if (commitments.Any(c => c.Status == CommitmentStatus.Proposed))
            return new("resources_proposed",
                "Resources proposed and reserved, waiting for the provider to accept before their deadline.",
                ["Tell the person help is being arranged, not yet confirmed.",
                 "Check get_case_status again for acceptance."],
                commitments);
        return new("awaiting_coordination",
            "Case received. No commitment yet: Eleos coordination still has to mobilise the remaining needs.",
            ["Tell the person the report arrived and help is being arranged.",
             "Check get_case_status for commitments and logistics legs."],
            commitments);
    }
}

/// <summary>
/// Immediate official referral (ontology Slice 4, Arlex
/// 2027-01-01): with immediate risk to life or health, the
/// territory emergency service comes first and nothing in Eleos —
/// questions, waves, paperwork — delays it. Eleos accompanies and
/// never replaces official services, and never hands out phone
/// numbers as its coordination: verified official actors receive
/// the incident inside the network, by layer and territory.
/// </summary>
public static class OfficialReferral
{
    public const string Guidance =
        "Immediate risk: contact the territory emergency number " +
        "first, now, without waiting for Eleos; stay with the " +
        "person if it is safe and they consent until the official " +
        "service arrives. Eleos accompanies and never replaces them.";
}
