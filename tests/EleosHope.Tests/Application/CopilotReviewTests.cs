using EleosHope.Domain.Alerts.Aggregates;
using EleosHope.Domain.Alerts.Enums;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Copilot review of PR #62-#68 (Arlex, 2027-01-01), spec v3.9:
/// strict directional territory containment, no shared EF-owned
/// Territory.Empty, alert timestamps normalized to UTC.
/// </summary>
public class CopilotReviewTests
{
    [Fact]
    public void Territory_Empty_IsNeverShared()
    {
        Assert.NotSame(Territory.Empty, Territory.Empty);
    }

    [Fact]
    public void Territory_StrictlyCovers_MissingGeographyIsNotProof()
    {
        var competence = Territory.Create(
            "España", "Comunitat Valenciana", "Valencia", "460").Value;
        Assert.True(competence.StrictlyCovers(Territory.Create(
            "España", "Comunitat Valenciana", "València", "46035").Value));
        // Country alone is no proof of local competence.
        Assert.False(competence.StrictlyCovers(Territory.Create(
            "España").Value));
        Assert.False(competence.StrictlyCovers(Territory.Empty));
        Assert.False(Territory.Empty.StrictlyCovers(competence));
        // Directional postal prefix: narrow never covers wider.
        var narrow = Territory.Create("España", null, null, "46035").Value;
        Assert.False(narrow.StrictlyCovers(Territory.Create(
            "España", null, null, "460").Value));
        Assert.False(narrow.Covers(Territory.Create(
            "España", null, null, "460").Value));
        // A destination omitting a competence level is not
        // proven inside it (Copilot review, PR #70): no locality,
        // no region and no postal code all fail strict cover.
        Assert.False(competence.StrictlyCovers(Territory.Create(
            "España", "Comunitat Valenciana", null, "46035").Value));
        Assert.False(competence.StrictlyCovers(Territory.Create(
            "España", null, "Valencia", "46035").Value));
        Assert.False(competence.StrictlyCovers(Territory.Create(
            "España", "Comunitat Valenciana", "Valencia").Value));
        Assert.False(competence.StrictlyCovers(Territory.Create(
            null, "Comunitat Valenciana", "Valencia", "46035").Value));
        // Other locality excluded.
        Assert.False(competence.StrictlyCovers(Territory.Create(
            "España", "Comunitat Valenciana", "Torrent", "46900").Value));
    }

    [Fact]
    public void Territory_PartialQueryListing_StrictAuthorizationUnchanged()
    {
        // Copilot review, PR #73: listing alerts is a partial
        // search — a region-only query finds an alert naming
        // its locality — while authorization stays strict.
        var alert = Territory.Create(
            "España", "Comunitat Valenciana", "Valencia").Value;
        Assert.True(alert.MatchesPartialQuery(Territory.Create(
            null, "Comunitat Valenciana").Value));
        Assert.True(alert.MatchesPartialQuery(Territory.Create(
            "España", "Comunitat Valenciana").Value));
        // A conflicting locality still excludes the alert.
        Assert.False(alert.MatchesPartialQuery(Territory.Create(
            "España", null, "Benimàmet", "46035").Value));
        // Disjoint partials never connect through country alone.
        Assert.False(alert.MatchesPartialQuery(Territory.Create(
            "España", null, null, "46035").Value));
        // Strict cover is unchanged: the same region-only
        // destination is not proven inside the competence.
        Assert.False(alert.StrictlyCovers(Territory.Create(
            "España", "Comunitat Valenciana").Value));
    }

    [Fact]
    public void ExternalAlert_TimestampsNormalizedToUtc()
    {
        var issued = new DateTimeOffset(2027, 1, 1, 12, 0, 0,
            TimeSpan.FromHours(2));
        var alert = ExternalPredictionAlert.Register(
            ExternalAlertSourceKind.Climatological, "AEMET", "ref-1",
            "DANA", "Aviso", null, ExternalAlertSeverity.Warning,
            Territory.Create("España", null, "Valencia").Value,
            issued, issued, issued.AddHours(6),
            Guid.NewGuid(), issued);
        Assert.True(alert.IsSuccess);
        Assert.Equal(TimeSpan.Zero, alert.Value.IssuedAt.Offset);
        Assert.Equal(10, alert.Value.IssuedAt.Hour);
        Assert.Equal(TimeSpan.Zero, alert.Value.ValidUntil!.Value.Offset);
        Assert.Equal(TimeSpan.Zero, alert.Value.ReceivedAt.Offset);
    }
}
