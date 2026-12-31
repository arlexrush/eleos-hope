using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.Ontology;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Slice 1 of the universal incident ontology (Arlex, 2026-12-31):
/// layer and event type on the incident, typed variables per type,
/// language of the incident, actor layers per type — without
/// breaking reports made the old way.
/// </summary>
public class IncidentOntologyTests
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 31, 20, 29, 0, TimeSpan.Zero);

    private static CareCase Report(
        IncidentEventType? eventType = null,
        IncidentLayer? layer = null,
        string? language = null,
        IReadOnlyList<IncidentVariableInput>? variables = null) =>
        CareCase.Report(
            Guid.NewGuid(), GeoPoint.Create(39.4699, -0.3763).Value,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(UrgencyLevel.Medium), Consent.Unknown(), Now,
            eventType, layer, language, variables).Value;

    [Fact]
    public void Catalog_CoversEveryEventType_InItsLayer_WithAttendingLayers()
    {
        foreach (var type in Enum.GetValues<IncidentEventType>())
        {
            var definition = IncidentCatalog.Of(type);
            Assert.Equal(type, definition.Type);
            Assert.NotEmpty(definition.AttendingLayers);
            Assert.NotEmpty(definition.Label);
            // Variable keys are unique per type.
            Assert.Equal(
                definition.Variables.Count,
                definition.Variables.Select(v => v.Key).Distinct().Count());
        }
        // All four layers modelled from the start.
        foreach (var layer in Enum.GetValues<IncidentLayer>())
            Assert.Contains(IncidentCatalog.All, d => d.Layer == layer);
    }

    [Fact]
    public void LegacyReport_DefaultsToIndividualFoodWaterSpanish()
    {
        var careCase = Report();
        Assert.Equal(IncidentLayer.Individual, careCase.Layer);
        Assert.Equal(IncidentEventType.FoodWater, careCase.EventType);
        Assert.Equal("es", careCase.Language);
        var view = careCase.ToPublicView();
        Assert.Equal("Individuo", view.LayerLabel);
        Assert.Equal("Comida / agua", view.EventTypeLabel);
    }

    [Theory]
    [InlineData(NeedType.Food, IncidentEventType.FoodWater)]
    [InlineData(NeedType.Blanket, IncidentEventType.ShelterClothingHygiene)]
    [InlineData(NeedType.Bed, IncidentEventType.SleepShelter)]
    [InlineData(NeedType.Presence, IncidentEventType.LonelinessCompany)]
    [InlineData(NeedType.Healthcare, IncidentEventType.HealthcareSupport)]
    [InlineData(NeedType.Electricity, IncidentEventType.ElectricityCharging)]
    public void CurrentNeeds_InferIndividualLayerTypes(
        NeedType need, IncidentEventType expected)
    {
        var inferred = IncidentCatalog.InferFromNeeds([need]);
        Assert.Equal(expected, inferred);
        Assert.Equal(
            IncidentLayer.Individual, IncidentCatalog.Of(inferred).Layer);
    }

    [Fact]
    public void EmotionalSignal_RequiresSignalAndRisk_WithoutDiagnosis()
    {
        var missing = CareCase.Report(
            Guid.NewGuid(), GeoPoint.Create(39.4699, -0.3763).Value,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(UrgencyLevel.High), Consent.Unknown(), Now,
            IncidentEventType.EmotionalDistressSignal);
        Assert.True(missing.IsFailure);
        Assert.Equal("case.variable_required", missing.Error.Code);

        var calm = Report(
            IncidentEventType.EmotionalDistressSignal,
            variables:
            [
                new IncidentVariableInput(
                    "observedSignal", TextValue: "Llora y dice que no puede más"),
                new IncidentVariableInput(
                    "riskToSelfOrOthers", BoolValue: false),
            ]);
        Assert.Equal(
            [IncidentLayer.Individual], calm.AttendingLayers());

        // With risk, official emergency services join the attending
        // layers; Eleos accompanies, never diagnoses.
        var atRisk = Report(
            IncidentEventType.EmotionalDistressSignal,
            variables:
            [
                new IncidentVariableInput(
                    "observedSignal", TextValue: "Dice que quiere hacerse daño"),
                new IncidentVariableInput(
                    "riskToSelfOrOthers", BoolValue: true),
            ]);
        Assert.Contains(IncidentLayer.Emergency, atRisk.AttendingLayers());
    }

    [Fact]
    public void Loneliness_TypedVariables_AreValidatedAgainstCatalog()
    {
        var ok = Report(
            IncidentEventType.LonelinessCompany, language: "pt-br",
            variables:
            [
                new IncidentVariableInput("contactMode", TextValue: "visit"),
                new IncidentVariableInput(
                    "desiredFrequency", TextValue: "weekly"),
            ]);
        Assert.Equal("pt-BR", ok.Language);
        Assert.Equal(2, ok.Variables.Count);

        var badChoice = CareCase.Report(
            Guid.NewGuid(), GeoPoint.Create(39.4699, -0.3763).Value,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(UrgencyLevel.Low), Consent.Unknown(), Now,
            IncidentEventType.LonelinessCompany,
            variables: [new IncidentVariableInput(
                "contactMode", TextValue: "smoke_signal")]);
        Assert.True(badChoice.IsFailure);
        Assert.Equal("case.variable_choice", badChoice.Error.Code);

        var unknown = CareCase.Report(
            Guid.NewGuid(), GeoPoint.Create(39.4699, -0.3763).Value,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(UrgencyLevel.Low), Consent.Unknown(), Now,
            IncidentEventType.LonelinessCompany,
            variables: [new IncidentVariableInput(
                "diagnosis", TextValue: "depresión")]);
        Assert.True(unknown.IsFailure);
        Assert.Equal("case.variable_unknown", unknown.Error.Code);
    }

    [Fact]
    public void DeclaredLayer_MustMatchCatalogLayerOfType()
    {
        var mismatch = CareCase.Report(
            Guid.NewGuid(), GeoPoint.Create(39.4699, -0.3763).Value,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(UrgencyLevel.High), Consent.Unknown(), Now,
            IncidentEventType.HouseholdWithoutFood,
            layer: IncidentLayer.Individual);
        Assert.True(mismatch.IsFailure);
        Assert.Equal("case.layer_mismatch", mismatch.Error.Code);

        var family = Report(
            IncidentEventType.HouseholdWithoutFood,
            layer: IncidentLayer.Family,
            variables:
            [
                new IncidentVariableInput("householdSize", NumberValue: 4),
                new IncidentVariableInput("hasMinors", BoolValue: true),
            ]);
        Assert.Equal(IncidentLayer.Family, family.Layer);
        Assert.Contains(IncidentLayer.Family, family.AttendingLayers());
    }

    [Fact]
    public void InvalidLanguage_IsRejected()
    {
        var result = CareCase.Report(
            Guid.NewGuid(), GeoPoint.Create(39.4699, -0.3763).Value,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(UrgencyLevel.Low), Consent.Unknown(), Now,
            language: "español!");
        Assert.True(result.IsFailure);
        Assert.Equal("case.language", result.Error.Code);
    }

    [Fact]
    public async Task CreateCase_Classified_CarriesClassificationAndVariables()
    {
        var cases = new FakeCareCaseRepository();
        var handler = new CreateCaseHandler(
            cases, new FakeUnitOfWork(), new FakeEventPublisher(),
            new FakeClock(Now),
            new FakeCurrentActor(
                Guid.NewGuid(), ActorRole.Monitor, Scopes.CasesReport));

        var result = await handler.HandleAsync(new CreateCaseCommand(
            39.4699, -0.3763, "Benimàmet", 1, UrgencyLevel.Medium,
            ConsentStatus.Granted,
            [new NeedInput(NeedType.Presence, 1)],
            [],
            Layer: IncidentLayer.Individual,
            EventType: IncidentEventType.LonelinessCompany,
            Language: "es",
            Variables:
            [
                new IncidentVariableInput("contactMode", TextValue: "either"),
            ]));

        Assert.True(result.IsSuccess);
        Assert.Equal(
            IncidentEventType.LonelinessCompany,
            result.Value.PublicView.EventType);
        Assert.Equal("Soledad / compañía", result.Value.PublicView.EventTypeLabel);
        Assert.Single(result.Value.Variables);
        Assert.Equal("contactMode", result.Value.Variables[0].Key);
    }

    [Fact]
    public async Task CreateCase_Unclassified_InfersTypeFromNeeds()
    {
        var cases = new FakeCareCaseRepository();
        var handler = new CreateCaseHandler(
            cases, new FakeUnitOfWork(), new FakeEventPublisher(),
            new FakeClock(Now),
            new FakeCurrentActor(
                Guid.NewGuid(), ActorRole.Monitor, Scopes.CasesReport));

        var result = await handler.HandleAsync(new CreateCaseCommand(
            39.4699, -0.3763, "Benimàmet", 1, UrgencyLevel.High,
            ConsentStatus.Unknown,
            [new NeedInput(NeedType.Blanket, 1)],
            []));

        Assert.True(result.IsSuccess);
        Assert.Equal(IncidentLayer.Individual, result.Value.PublicView.Layer);
        Assert.Equal(
            IncidentEventType.ShelterClothingHygiene,
            result.Value.PublicView.EventType);
        Assert.Equal("es", result.Value.PublicView.Language);
    }
}
