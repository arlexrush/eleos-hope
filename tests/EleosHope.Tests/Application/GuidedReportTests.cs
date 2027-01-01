using EleosHope.Application.Abstractions;
using EleosHope.Application.Features.Cases;
using EleosHope.Domain.Cases.Aggregates;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Cases.ValueObjects;
using EleosHope.Domain.Coordination.Aggregates;
using EleosHope.Domain.Identity.Enums;
using EleosHope.Domain.Providers.Aggregates;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.SharedKernel.ValueObjects;
using Xunit;

namespace EleosHope.Tests.Application;

/// <summary>
/// Slice 2 of the ontology (Arlex, 2027-01-01): guided report. The
/// agent fetches the catalog, classifies into one event type and
/// asks only that type's variables; the console shows type, layer
/// and captured variables only to who reported or accepted.
/// </summary>
public class GuidedReportTests
{
    private static readonly DateTimeOffset Now =
        new(2027, 1, 1, 1, 26, 0, TimeSpan.Zero);

    private static GetIncidentCatalogHandler Catalog(params string[] scopes) =>
        new(new FakeCurrentActor(
            Guid.NewGuid(), ActorRole.Monitor, scopes));

    [Fact]
    public async Task Catalog_AllLayersAndTypes_WithAskableVariables()
    {
        var result = await Catalog(Scopes.CasesReport)
            .HandleAsync(new GetIncidentCatalogQuery());

        Assert.True(result.IsSuccess);
        Assert.Equal("0.2", result.Value.OntologyVersion);
        Assert.Equal(4, result.Value.Layers.Count);
        Assert.Equal(
            Enum.GetValues<IncidentEventType>().Length,
            result.Value.Types.Count);
        Assert.Contains(result.Value.Instructions,
            i => i.Contains("ONE event type"));
        Assert.Contains(result.Value.Instructions,
            i => i.Contains("never invent"));
        foreach (var type in result.Value.Types)
        {
            Assert.NotEmpty(type.Label);
            Assert.NotEmpty(type.AttendingLayers);
            Assert.NotEmpty(type.SuggestedNeeds);
            foreach (var variable in type.Variables)
            {
                Assert.Contains(variable.ValueSlot,
                    new[] { "textValue", "numberValue", "boolValue" });
                Assert.Contains(variable.Label, variable.Ask);
                if (variable.Kind == "Choice")
                    Assert.NotEmpty(variable.Choices);
            }
        }
    }

    [Fact]
    public async Task Catalog_FilterByType_ReturnsOnlyThatTypeGuidance()
    {
        var result = await Catalog(Scopes.CasesReport).HandleAsync(
            new GetIncidentCatalogQuery(
                EventType: IncidentEventType.EmotionalDistressSignal));

        Assert.True(result.IsSuccess);
        var type = Assert.Single(result.Value.Types);
        Assert.Equal(IncidentLayer.Individual, type.Layer);
        var signal = Assert.Single(type.Variables,
            v => v.Key == "observedSignal");
        Assert.True(signal.Required);
        Assert.Equal("textValue", signal.ValueSlot);
        Assert.Contains("Pregunta siempre", signal.Ask);
        var risk = Assert.Single(type.Variables,
            v => v.Key == "riskToSelfOrOthers");
        Assert.True(risk.Required);
        Assert.Equal("boolValue", risk.ValueSlot);
        // Signal without diagnosis, official referral with risk.
        Assert.Contains(type.Guidance,
            g => g.Contains("never a diagnosis"));
        Assert.DoesNotContain(type.Variables, v => v.Key == "diagnosis");
    }

    [Fact]
    public async Task Catalog_FilterByLayer_AndChoiceLabels()
    {
        var result = await Catalog(Scopes.CasesReport).HandleAsync(
            new GetIncidentCatalogQuery(Layer: IncidentLayer.Family));

        Assert.True(result.IsSuccess);
        Assert.All(result.Value.Types,
            t => Assert.Equal(IncidentLayer.Family, t.Layer));
        var household = Assert.Single(result.Value.Types,
            t => t.EventType == IncidentEventType.HouseholdWithoutFood);
        Assert.Contains(household.Guidance,
            g => g.Contains("ask the monitor their link"));
        Assert.Contains(household.Guidance,
            g => g.Contains("sums their requirements"));

        var loneliness = await Catalog(Scopes.CasesReport).HandleAsync(
            new GetIncidentCatalogQuery(
                EventType: IncidentEventType.LonelinessCompany));
        var contact = Assert.Single(
            Assert.Single(loneliness.Value.Types).Variables,
            v => v.Key == "contactMode");
        Assert.Contains(contact.Choices,
            c => c.Value == "visit" && c.Label == "Visita");
    }

    [Fact]
    public async Task Catalog_RequiresReportScope()
    {
        var result = await Catalog()
            .HandleAsync(new GetIncidentCatalogQuery());
        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task ConsoleVariables_OnlyReporterOrAcceptedProvider()
    {
        var monitorId = Guid.NewGuid();
        var providerActorId = Guid.NewGuid();
        var cases = new FakeCareCaseRepository();
        var providers = new FakeProviderRepository();
        var commitments = new FakeCommitmentRepository();
        var clock = new FakeClock(Now);

        var careCase = CareCase.Report(
            monitorId, GeoPoint.Create(39.5028, -0.4186).Value,
            PublicLocation.Create("Benimàmet").Value, 1,
            Urgency.Of(UrgencyLevel.Medium), Consent.Granted(), Now,
            IncidentEventType.LonelinessCompany,
            variables:
            [
                new IncidentVariableInput("contactMode", TextValue: "visit"),
                new IncidentVariableInput(
                    "desiredFrequency", TextValue: "weekly"),
            ]).Value;
        careCase.AddNeed(NeedType.Presence, 1);
        cases.Store[careCase.Id] = careCase;

        var provider = Provider.Register(
            providerActorId, ProviderKind.Person, "Vecina").Value;
        providers.Store[provider.Id] = provider;
        var commitment = Commitment.Propose(
            careCase.Id, provider.Id, Guid.NewGuid(), 1, Now.AddMinutes(15));
        commitments.Store[commitment.Id] = commitment;

        async Task<ConsoleIncident> CardFor(Guid actorId, ActorRole role)
        {
            var result = await new ListMyIncidentsHandler(
                    cases, commitments, providers, clock,
                    new FakeCurrentActor(actorId, role, Scopes.CasesReadOwn))
                .HandleAsync(new ListMyIncidentsQuery());
            Assert.True(result.IsSuccess);
            return Assert.Single(
                result.Value.Active.Concat(result.Value.AwaitingConfirmation));
        }

        // Merely proposed: type and layer, never variable values.
        var proposed = await CardFor(providerActorId, ActorRole.Provider);
        Assert.Equal("Soledad / compañía", proposed.EventTypeLabel);
        Assert.Equal("Individuo", proposed.LayerLabel);
        Assert.Null(proposed.Variables);

        // Reporting monitor: variables with server labels, readable.
        var monitor = await CardFor(monitorId, ActorRole.Monitor);
        Assert.NotNull(monitor.Variables);
        Assert.Contains(monitor.Variables!,
            v => v.Label == "Si acepta visita o llamada"
                && v.DisplayValue == "Visita");
        Assert.Contains(monitor.Variables!,
            v => v.DisplayValue == "Semanal");

        // After acceptance the provider sees them too.
        Assert.True(commitment.Accept(Now).IsSuccess);
        var accepted = await CardFor(providerActorId, ActorRole.Provider);
        Assert.NotNull(accepted.Variables);
        Assert.Equal(2, accepted.Variables!.Count);
    }
}
