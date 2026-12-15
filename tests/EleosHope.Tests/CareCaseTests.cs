using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.Events;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests;

public class CareCaseTests
{
    private static CareCase NewCase()
    {
        var exact = GeoPoint.Create(39.4699, -0.3763).Value;
        var area = PublicLocation.Create("Benimaclet").Value;
        return CareCase.Report(
            Guid.NewGuid(), exact, area, peopleCount: 1,
            Urgency.Of(UrgencyLevel.High), Consent.Unknown(), DateTimeOffset.UtcNow).Value;
    }

    [Fact]
    public void Report_RaisesCaseReported()
    {
        var careCase = NewCase();
        Assert.Contains(careCase.DomainEvents, e => e is CaseReported);
        Assert.Equal(CaseStatus.Reported, careCase.Status);
    }

    [Fact]
    public void Close_WithoutOutcomeOrReason_Fails()
    {
        var careCase = NewCase();
        var result = careCase.Close(outcome: null, closureReason: null);
        Assert.True(result.IsFailure);
        Assert.NotEqual(CaseStatus.Closed, careCase.Status);
    }

    [Fact]
    public void Close_WithOutcome_SucceedsAndRaisesEvent()
    {
        var careCase = NewCase();
        var result = careCase.Close("Acogido en recurso municipal", closureReason: null);
        Assert.True(result.IsSuccess);
        Assert.Equal(CaseStatus.Closed, careCase.Status);
        Assert.Contains(careCase.DomainEvents, e => e is OutcomeRecorded);
    }

    [Fact]
    public void PublicView_NeverCarriesExactLocation()
    {
        var careCase = NewCase();
        var view = careCase.ToPublicView();
        Assert.Equal("Benimaclet", view.Area);
        // The projection type has no coordinate/address member at all.
        Assert.DoesNotContain(typeof(PublicCaseView).GetProperties(),
            p => p.PropertyType == typeof(GeoPoint));
    }

    [Fact]
    public void RemainingNeeds_SubtractsResourcesAtScene()
    {
        var careCase = NewCase();
        careCase.AddNeed(NeedType.Blanket, quantity: 2);
        careCase.AddNeed(NeedType.Water, quantity: 1);
        careCase.AddResourceAtScene(Guid.NewGuid(), NeedType.Water, quantity: 1);
        var remaining = careCase.RemainingNeeds();
        Assert.Single(remaining);
        Assert.Equal(NeedType.Blanket, remaining.First().Type);
    }

    [Fact]
    public void Escalate_ClosedCase_Fails()
    {
        var careCase = NewCase();
        careCase.Close(outcome: null, closureReason: "No localizado tras tres visitas");
        Assert.True(careCase.Escalate("Frío extremo").IsFailure);
    }
}
