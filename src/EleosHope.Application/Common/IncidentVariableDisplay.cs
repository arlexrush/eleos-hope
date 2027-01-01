using System.Globalization;
using EleosHope.Domain.Cases.Entities;
using EleosHope.Domain.Cases.Ontology;

namespace EleosHope.Application.Common;

/// <summary>
/// Human display of a captured ontology variable for the Eleos-served
/// console (Slice 2): the server label and a readable value, so the
/// console never invents wording and never shows raw choice codes
/// when a Spanish label is known. Labels follow the catalog language
/// of today (Spanish); the incident language travels beside them.
/// </summary>
public sealed record IncidentVariableView(
    string Key,
    string Label,
    string Kind,
    string DisplayValue);

public static class IncidentVariableDisplay
{
    private static readonly IReadOnlyDictionary<string, string> ChoiceLabels =
        new Dictionary<string, string>
        {
            ["visit"] = "Visita",
            ["call"] = "Llamada",
            ["either"] = "Visita o llamada",
            ["once"] = "Una vez",
            ["weekly"] = "Semanal",
            ["several_times_week"] = "Varias veces por semana",
            ["daily"] = "A diario",
            ["street"] = "Calle",
            ["substandard_housing"] = "Infravivienda",
            ["eviction"] = "Desahucio",
            ["other"] = "Otro",
            ["phone"] = "Móvil",
            ["medical_device"] = "Dispositivo médico",
            ["supply_cut"] = "Corte de suministro",
            ["serious_breakdown"] = "Avería grave",
            ["imminent_eviction"] = "Desahucio inminente",
            ["neighbour"] = "Vecinal",
            ["landlord"] = "Arrendador",
            ["administrative"] = "Administrativo",
            ["cold"] = "Frío",
            ["heat"] = "Calor",
        };

    public static string ChoiceLabel(string value) =>
        ChoiceLabels.GetValueOrDefault(value, value.Replace('_', ' '));

    public static IncidentVariableView Of(
        IncidentVariable variable, IncidentTypeDefinition definition)
    {
        var label = definition.Variables
            .FirstOrDefault(v => v.Key == variable.Key)?.Label ?? variable.Key;
        var display = variable.Kind switch
        {
            IncidentVariableKind.Boolean => variable.BoolValue == true ? "Sí" : "No",
            IncidentVariableKind.Number => variable.NumberValue is { } number
                ? number.ToString("0.###", CultureInfo.InvariantCulture)
                : string.Empty,
            IncidentVariableKind.Choice => ChoiceLabel(variable.TextValue ?? string.Empty),
            _ => variable.TextValue ?? string.Empty
        };
        return new IncidentVariableView(
            variable.Key, label, variable.Kind.ToString(), display);
    }
}
