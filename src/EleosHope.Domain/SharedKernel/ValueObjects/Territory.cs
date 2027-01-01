using System.Globalization;
using System.Text;
using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Domain.SharedKernel.ValueObjects;

/// <summary>
/// Administrative territory as data, worldwide (ontology v0.2,
/// Arlex 2026-12-31): country, region, locality and postal code are
/// configured per territory, never hardcoded per city. An incident
/// carries the territory it was born in; an official actor declares
/// the territory it has competence in, and sectorisation matches the
/// two — position identifies which actors decide in a zone, and those
/// actors receive the incident inside the network.
/// Every field is optional: what is unknown stays unknown and is
/// never invented. A declared competence only excludes an incident
/// when both sides name the same level and they differ; an unnamed
/// level on either side is decided by the actor's located service
/// area instead.
/// </summary>
public sealed class Territory : ValueObject
{
    // For EF Core materialisation.
    private Territory() { }

    private Territory(string? country, string? region, string? locality, string? postalCode)
    {
        Country = country;
        Region = region;
        Locality = locality;
        PostalCode = postalCode;
    }

    public string? Country { get; private set; }
    public string? Region { get; private set; }
    public string? Locality { get; private set; }
    public string? PostalCode { get; private set; }

    public bool IsEmpty =>
        Country is null && Region is null && Locality is null && PostalCode is null;

    public static Territory Empty { get; } = new(null, null, null, null);

    public static Result<Territory> Create(
        string? country = null, string? region = null,
        string? locality = null, string? postalCode = null)
    {
        var cleanedCountry = Clean(country);
        var cleanedRegion = Clean(region);
        var cleanedLocality = Clean(locality);
        var cleanedPostal = Clean(postalCode)?.Replace(" ", string.Empty)
            .ToUpperInvariant();
        if (cleanedCountry is { Length: > 100 }
            || cleanedRegion is { Length: > 100 }
            || cleanedLocality is { Length: > 100 }
            || cleanedPostal is { Length: > 20 })
            return Result.Failure<Territory>(new Error(
                "territory.too_long",
                "Territory fields are too long (country/region/locality 100, postal code 20)."));
        return Result.Success(new Territory(
            cleanedCountry, cleanedRegion, cleanedLocality, cleanedPostal));
    }

    /// <summary>
    /// True when this territory (an official actor's declared
    /// competence) covers <paramref name="incident"/>: every level
    /// both sides name must agree, and a declared postal code is a
    /// prefix competence (460 covers 46001). Levels the incident does
    /// not name do not exclude it here — the actor's located service
    /// area decides those, so an incident reported without territory
    /// data is never stranded by a form field.
    /// </summary>
    public bool Covers(Territory incident)
    {
        if (IsEmpty)
            return true;
        if (!LevelMatches(Country, incident.Country)
            || !LevelMatches(Region, incident.Region)
            || !LevelMatches(Locality, incident.Locality))
            return false;
        if (PostalCode is not null && incident.PostalCode is not null)
        {
            var competence = Normalize(PostalCode);
            var reported = Normalize(incident.PostalCode);
            if (!reported.StartsWith(competence, StringComparison.Ordinal)
                && !competence.StartsWith(reported, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    private static bool LevelMatches(string? competence, string? reported) =>
        competence is null || reported is null
        || Normalize(competence) == Normalize(reported);

    /// <summary>Case/accent-insensitive comparison key: "València"
    /// and "valencia" are the same locality.</summary>
    internal static string Normalize(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch)
                != UnicodeCategory.NonSpacingMark)
                builder.Append(char.ToUpperInvariant(ch));
        }
        return builder.ToString();
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Country;
        yield return Region;
        yield return Locality;
        yield return PostalCode;
    }
}
