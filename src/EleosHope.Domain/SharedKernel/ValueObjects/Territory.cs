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

    // Fresh instance every time: EF owned entities must never share
    // one tracked instance across aggregates (Copilot review, PR #65).
    public static Territory Empty => new(null, null, null, null);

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
            // Directional: competence 460 covers 46001, never the
            // reverse — a narrow competence does not cover a wider
            // reported territory (Copilot review, PR #67/#68).
            if (!reported.StartsWith(competence, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Strict directional containment for official competence and
    /// alert authorization: this territory must be non-empty and
    /// every level it names must be named and matched by
    /// <paramref name="target"/>; missing geography is never proof
    /// of coverage (Copilot review, PR #65/#67/#68).
    /// </summary>
    public bool StrictlyCovers(Territory target)
    {
        if (IsEmpty || target.IsEmpty)
            return false;
        // Every level this competence names must be named and
        // matched by the target: a destination that omits a
        // competence level is not proven inside it (Copilot
        // review, PR #70). At least one level beyond country must
        // also be shared and match.
        if (!StrictLevelMatches(Country, target.Country)
            || !StrictLevelMatches(Region, target.Region)
            || !StrictLevelMatches(Locality, target.Locality))
            return false;
        var sharedBeyondCountry =
            (Region is not null && target.Region is not null)
            || (Locality is not null && target.Locality is not null)
            || (PostalCode is not null && target.PostalCode is not null);
        if (!sharedBeyondCountry)
            return false;
        if (PostalCode is not null
            && (target.PostalCode is null
                || !Normalize(target.PostalCode).StartsWith(
                    Normalize(PostalCode), StringComparison.Ordinal)))
            return false;
        return true;
    }

    /// <summary>
    /// Partial-query matching for listing only (Copilot review,
    /// PR #73): this territory (an alert's) answers a search
    /// that names only some levels — a region-only query finds
    /// an alert that also names its locality, and a regional
    /// alert answers a locality query that also names its
    /// region. No level both sides name may conflict, and the
    /// two sides must share a matching level (beyond country
    /// whenever the query names one), so disjoint partial
    /// territories never connect through the country alone.
    /// This is search, never authorization: competence and
    /// alert registration keep <see cref="StrictlyCovers"/>.
    /// </summary>
    public bool MatchesPartialQuery(Territory query)
    {
        if (IsEmpty || query.IsEmpty)
            return false;
        if (!LevelMatches(Country, query.Country)
            || !LevelMatches(Region, query.Region)
            || !LevelMatches(Locality, query.Locality))
            return false;
        var postalShared = PostalCode is not null
            && query.PostalCode is not null;
        if (postalShared
            && !Normalize(PostalCode!).StartsWith(
                Normalize(query.PostalCode!), StringComparison.Ordinal)
            && !Normalize(query.PostalCode!).StartsWith(
                Normalize(PostalCode!), StringComparison.Ordinal))
            return false;
        var sharedBeyondCountry =
            (Region is not null && query.Region is not null)
            || (Locality is not null && query.Locality is not null)
            || postalShared;
        var queryBeyondCountry = query.Region is not null
            || query.Locality is not null
            || query.PostalCode is not null;
        if (queryBeyondCountry)
            return sharedBeyondCountry;
        return Country is not null && query.Country is not null;
    }

    private static bool StrictLevelMatches(
        string? competence, string? reported) =>
        competence is null
        || (reported is not null
            && Normalize(competence) == Normalize(reported));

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
