using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;

namespace EleosHope.Application.Features.Cases;

/// <summary>Relation the server found between an incoming family
/// report and an active one (ontology Slice 3).</summary>
public enum FamilyReportRelation
{
    /// <summary>No related active report: the report stands alone.</summary>
    None,
    /// <summary>Same household event beyond reasonable doubt: unify.</summary>
    SameHouseholdEvent,
    /// <summary>Possibly the same event, possibly another household:
    /// do not merge, flag for human follow-up.</summary>
    Doubtful,
    /// <summary>Same household event, reporter not verified as bound
    /// to it: their requirements are summed into the family's
    /// report from outside, with no access granted (Arlex,
    /// 2027-01-01).</summary>
    ExternalContribution
}

public sealed record FamilyReportMatch(
    FamilyReportRelation Relation, CareCase? Related, string Evidence);

/// <summary>
/// Server-side relation search for family self-reports (Arlex,
/// 2026-12-31): each agent reports what its person says without
/// knowing of the others, so the intelligence that unifies lives
/// here. A household may report through several members, each naming
/// a different need of the same event; Eleos must capture the whole
/// reality in one report without duplicating and without ever
/// merging two distinct households.
///
/// Unification is deliberately conservative — a wrong merge exposes
/// one household's needs to another's providers and loses a real
/// incident, which is worse than a duplicate a human can close:
/// only family-layer reports, same event type, same public area,
/// exact points within <see cref="SameHouseholdMeters"/> (the same
/// home, not merely the same street) and reported within
/// <see cref="Window"/>. A household-size variable that flatly
/// contradicts the standing report also blocks the merge.
/// Anything related but weaker — nearby but not the same home, a
/// different family type at the same home, contradictory household
/// size — is doubtful: no merge, flagged instead.
/// </summary>
public static class FamilyReportUnification
{
    /// <summary>Same home: GPS points of one household cluster here.</summary>
    public const double SameHouseholdMeters = 50;
    /// <summary>Related but possibly another household on the street.</summary>
    public const double NearbyMeters = 300;
    public static readonly TimeSpan Window = TimeSpan.FromHours(72);

    public static FamilyReportMatch Match(
        IReadOnlyList<CareCase> activeCases,
        IncidentLayer layer, IncidentEventType eventType,
        string publicArea, double latitude, double longitude,
        IReadOnlyList<IncidentVariableInput>? variables,
        DateTimeOffset now, Guid reporterActorId = default,
        FamilyLink? link = null)
    {
        if (layer != IncidentLayer.Family)
            return new(FamilyReportRelation.None, null, "not family layer");

        FamilyReportMatch? doubtful = null;
        foreach (var candidate in activeCases
                     .Where(c => c.Layer == IncidentLayer.Family
                                 && c.Status != CaseStatus.Closed
                                 && now - c.ReportedAt <= Window
                                 && c.ReportedAt <= now)
                     .OrderByDescending(c => c.ReportedAt))
        {
            var sameArea = string.Equals(
                Normalize(candidate.PublicLocation.Area), Normalize(publicArea),
                StringComparison.Ordinal);
            if (!sameArea)
                continue;
            var meters = DistanceMeters(
                candidate.ExactLocation.Latitude, candidate.ExactLocation.Longitude,
                latitude, longitude);
            if (meters > NearbyMeters)
                continue;

            var sameType = candidate.EventType == eventType;
            var sameHome = meters <= SameHouseholdMeters;
            var sizeConflict = HouseholdSizeConflicts(candidate, variables);
            var evidence =
                $"same public area '{candidate.PublicLocation.Area}', " +
                $"{(sameHome ? "same home" : "nearby, not the same home")} " +
                $"({meters:F0} m), " +
                $"{(sameType ? "same event type" : $"different family type {candidate.EventType} vs {eventType}")}, " +
                $"reported {(now - candidate.ReportedAt).TotalHours:F1} h ago" +
                (sizeConflict ? ", contradictory household size" : "");

            // Verified association required for access (Copilot
            // review, PR #64): proximity alone never grants access
            // to another household's report. Only a reporter already
            // bound to the standing case unifies into it as a
            // reporter. Anyone else who declared their link with
            // the family (Arlex, 2027-01-01) contributes their
            // requirements from outside: summed into the family's
            // report, no second incident, and no access to the
            // case, its exact point or its household variables —
            // only the outcome of their own report. Declaring
            // HouseholdMember without verification changes nothing:
            // declaration is a statement, never proof.
            var verifiedReporter = reporterActorId != Guid.Empty
                && candidate.IsReporter(reporterActorId);
            if (sameHome && sameType && !sizeConflict && verifiedReporter)
                return new(FamilyReportRelation.SameHouseholdEvent, candidate, evidence);
            if (sameHome && sameType && !sizeConflict && link is { } declared)
                return new(FamilyReportRelation.ExternalContribution, candidate,
                    evidence + $", declared link {declared}, unverified: " +
                    "requirements added from outside, no access granted");
            if (sameHome && sameType && !sizeConflict)
                evidence += ", unverified household association: no merge, no access granted";
            doubtful ??= new FamilyReportMatch(FamilyReportRelation.Doubtful, candidate, evidence);
        }
        return doubtful ?? new(FamilyReportRelation.None, null, "no related active family report");
    }

    private static bool HouseholdSizeConflicts(
        CareCase candidate, IReadOnlyList<IncidentVariableInput>? variables)
    {
        var incoming = variables?.FirstOrDefault(v => v.Key == "householdSize")?.NumberValue;
        var standing = candidate.Variables
            .FirstOrDefault(v => v.Key == "householdSize")?.NumberValue;
        return incoming is { } i && standing is { } s && Math.Abs(i - s) >= 3;
    }

    private static string Normalize(string area) =>
        area.Trim().ToLowerInvariant();

    internal static double DistanceMeters(
        double lat1, double lon1, double lat2, double lon2)
    {
        const double earthRadius = 6_371_000;
        var dLat = (lat2 - lat1) * Math.PI / 180;
        var dLon = (lon2 - lon1) * Math.PI / 180;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
            + Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180)
            * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * earthRadius * Math.Asin(Math.Sqrt(a));
    }
}
