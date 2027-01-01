using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.Providers.Entities;
using EleosHope.Domain.Providers.Enums;
using EleosHope.Domain.Providers.Events;
using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.Base;
using EleosHope.Domain.SharedKernel.Results;
using EleosHope.Domain.SharedKernel.ValueObjects;

namespace EleosHope.Domain.Providers.Aggregates;

/// <summary>Any person or organisation can be a provider, including the monitor.</summary>
public sealed class Provider : AggregateRoot<Guid>
{
    private readonly List<ProviderNode> _nodes = [];
    private readonly List<CapacityOffer> _capacityOffers = [];
    private readonly List<TransportOffer> _transportOffers = [];
    // Actor layers this provider attends (ontology Slice 4): every
    // provider starts as a community actor of layers Individual and
    // Family — nearby people with minimal resources. Emergency and
    // Catastrophe only become effective through a verified
    // institutional profile (see EffectiveAttendingLayers).
    private List<string> _attendingLayerNames =
        [nameof(IncidentLayer.Individual), nameof(IncidentLayer.Family)];
    private Territory? _territory = Territory.Empty;

    // For EF Core materialisation.
    private Provider() { }

    private Provider(Guid id, Guid actorId, ProviderKind kind, string displayName) : base(id)
    {
        ActorId = actorId;
        Kind = kind;
        DisplayName = displayName;
    }

    public Guid ActorId { get; private set; }
    public ProviderKind Kind { get; private set; }
    public string DisplayName { get; private set; } = null!;

    // Institutional profile (ontology Slice 4, Arlex 2027-01-01):
    // official services — emergency, health, fire, civil protection
    // and the social services of each locality — are members of the
    // network by territory and geographic competence, receiving the
    // incident inside Eleos. The claim is verified by
    // Eleos_Coordinador/Administrator before it attends anything of
    // the emergency layer; nobody self-assigns official competence.
    public OfficialServiceKind? OfficialKind { get; private set; }
    public InstitutionalVerificationStatus InstitutionalStatus { get; private set; }
        = InstitutionalVerificationStatus.None;
    public Guid? InstitutionalDecidedByActorId { get; private set; }
    public DateTimeOffset? InstitutionalDecidedAt { get; private set; }
    public string? InstitutionalDecisionNote { get; private set; }

    /// <summary>Territory of geographic competence; empty for an
    /// ordinary community provider, whose located service area is
    /// its only geographic limit.</summary>
    public Territory Territory => _territory ?? Territory.Empty;

    /// <summary>Declared actor layers, as stored.</summary>
    public IReadOnlyList<IncidentLayer> AttendingLayers =>
        _attendingLayerNames
            .Select(name => Enum.TryParse<IncidentLayer>(name, out var layer)
                ? layer : (IncidentLayer?)null)
            .Where(layer => layer is not null)
            .Select(layer => layer!.Value)
            .Distinct()
            .ToList();

    /// <summary>
    /// Layers this provider may actually receive incidents for:
    /// Emergency and Catastrophe count only with a verified
    /// institutional profile. A pending or rejected claim attends
    /// exactly like the community actor it also is — no more.
    /// </summary>
    public IReadOnlyList<IncidentLayer> EffectiveAttendingLayers =>
        InstitutionalStatus == InstitutionalVerificationStatus.Verified
            ? AttendingLayers
            : AttendingLayers
                .Where(layer => layer is IncidentLayer.Individual
                    or IncidentLayer.Family)
                .ToList();

    public bool IsVerifiedInstitution =>
        InstitutionalStatus == InstitutionalVerificationStatus.Verified
        && OfficialKind is not null;

    /// <summary>
    /// Declares (or re-declares) the institutional profile of this
    /// provider: official service kind, territory of competence and
    /// actor layers it asks to attend. Always lands in
    /// PendingVerification — re-declaring a verified profile suspends
    /// its emergency competence until re-verified, so competence
    /// never changes silently under a verification granted for
    /// another territory.
    /// </summary>
    public Result DeclareInstitutionalProfile(
        OfficialServiceKind kind, Territory territory,
        IReadOnlyList<IncidentLayer> attendingLayers)
    {
        if (!Enum.IsDefined(kind))
            return Result.Failure(new Error(
                "provider.official_kind", "Unknown official service kind."));
        if (territory.IsEmpty || territory.Country is null
            || (territory.Region is null && territory.Locality is null
                && territory.PostalCode is null))
            return Result.Failure(new Error(
                "provider.territory",
                "An official actor declares its territory of competence: " +
                "country plus region, locality or postal code."));
        var layers = attendingLayers.Distinct().ToList();
        if (layers.Count == 0 || layers.Any(layer => !Enum.IsDefined(layer)))
            return Result.Failure(new Error(
                "provider.attending_layers",
                "Declare at least one known actor layer."));
        if (!layers.Contains(IncidentLayer.Emergency)
            && !layers.Contains(IncidentLayer.Catastrophe))
            return Result.Failure(new Error(
                "provider.attending_layers",
                "An institutional profile attends the Emergency " +
                "and/or Catastrophe layer; add Individual/Family " +
                "only as well, never instead."));
        Kind = ProviderKind.PublicService;
        OfficialKind = kind;
        _territory = territory;
        _attendingLayerNames = layers.Select(layer => layer.ToString()).ToList();
        InstitutionalStatus = InstitutionalVerificationStatus.PendingVerification;
        InstitutionalDecidedByActorId = null;
        InstitutionalDecidedAt = null;
        InstitutionalDecisionNote = null;
        return Result.Success();
    }

    /// <summary>
    /// Eleos_Coordinador/Administrator decision on a pending
    /// institutional claim. Only a verified profile receives
    /// emergency-layer incidents; a rejected one keeps attending as
    /// a community actor in the layers it declared for that.
    /// </summary>
    public Result DecideInstitutionalProfile(
        Guid decidedByActorId, DateTimeOffset now, bool approve, string? note = null)
    {
        if (InstitutionalStatus != InstitutionalVerificationStatus.PendingVerification)
            return Result.Failure(new Error(
                "provider.institutional_not_pending",
                "Only a pending institutional profile can be verified or rejected."));
        InstitutionalStatus = approve
            ? InstitutionalVerificationStatus.Verified
            : InstitutionalVerificationStatus.Rejected;
        InstitutionalDecidedByActorId = decidedByActorId;
        InstitutionalDecidedAt = now;
        InstitutionalDecisionNote = string.IsNullOrWhiteSpace(note)
            ? null : note.Trim()[..Math.Min(note.Trim().Length, 1000)];
        return Result.Success();
    }

    /// <summary>
    /// Layer-and-territory eligibility for one incident (ontology
    /// Slice 4): the layers decide who receives an incident, not
    /// mere closeness. The provider must effectively attend at
    /// least one of the incident's attending layers, its declared
    /// territory must cover the incident's territory, and when it
    /// would attend only through the Emergency/Catastrophe layer
    /// its official service kind must be competent for that event
    /// type — social services do not receive a person injured.
    /// Distance and the located service area are checked by the
    /// caller, which knows the offer.
    /// </summary>
    public bool CanAttend(
        IncidentEventType eventType,
        IReadOnlyList<IncidentLayer> incidentAttendingLayers,
        Territory incidentTerritory)
    {
        var matched = EffectiveAttendingLayers
            .Intersect(incidentAttendingLayers).ToList();
        if (matched.Count == 0)
            return false;
        var communityMatch = matched.Any(layer =>
            layer is IncidentLayer.Individual or IncidentLayer.Family);
        if (communityMatch)
            return Territory.Covers(incidentTerritory);
        // Official-only match: strict directional containment —
        // missing incident geography never proves competence
        // (Copilot review, PR #65).
        return IsVerifiedInstitution
            && Territory.StrictlyCovers(incidentTerritory)
            && OfficialKindCanAttend(OfficialKind!.Value, eventType);
    }

    private static bool OfficialKindCanAttend(
        OfficialServiceKind kind, IncidentEventType eventType) =>
        eventType switch
        {
            IncidentEventType.InjuredOrUnconscious =>
                kind is OfficialServiceKind.Emergency
                    or OfficialServiceKind.FireAndRescue
                    or OfficialServiceKind.Health
                    or OfficialServiceKind.CivilProtection
                    or OfficialServiceKind.PublicSafety,
            IncidentEventType.NonVitalHealthCrisis
                or IncidentEventType.HealthcareSupport =>
                kind is OfficialServiceKind.Health
                    or OfficialServiceKind.Emergency,
            IncidentEventType.MentalHealthCrisisWithRisk
                or IncidentEventType.EmotionalDistressSignal =>
                kind is OfficialServiceKind.Health
                    or OfficialServiceKind.Emergency
                    or OfficialServiceKind.SocialServices
                    or OfficialServiceKind.PublicSafety,
            IncidentEventType.ExtremeWeatherExposure =>
                kind is OfficialServiceKind.Emergency
                    or OfficialServiceKind.FireAndRescue
                    or OfficialServiceKind.CivilProtection
                    or OfficialServiceKind.SocialServices
                    or OfficialServiceKind.Health,
            // The social services of each locality are the actors of
            // this type (Arlex, 2026-12-31).
            IncidentEventType.UrgentLocalSocialNeed =>
                kind is OfficialServiceKind.SocialServices,
            IncidentEventType.MinorOrDependentAtRisk =>
                kind is OfficialServiceKind.SocialServices
                    or OfficialServiceKind.PublicSafety
                    or OfficialServiceKind.Emergency
                    or OfficialServiceKind.Health,
            IncidentEventType.HousingHabitat =>
                kind is OfficialServiceKind.SocialServices
                    or OfficialServiceKind.CivilProtection,
            IncidentEventType.PostDisasterReunification =>
                kind is OfficialServiceKind.SocialServices
                    or OfficialServiceKind.Emergency
                    or OfficialServiceKind.CivilProtection,
            // Catastrophe types (Slice 5): the service kind bounds
            // competence inside the layer, as in layer 3 — an
            // unspecified official service receives none of them.
            // Prevention is civil-protection/emergency work;
            // impact and armed conflict go to rescue, health,
            // civil protection and public safety; post-impact
            // basic needs and reconstruction also to social
            // services, which attend the territory afterwards.
            IncidentEventType.DisasterAlertPrevention =>
                kind is OfficialServiceKind.CivilProtection
                    or OfficialServiceKind.Emergency
                    or OfficialServiceKind.FireAndRescue
                    or OfficialServiceKind.PublicSafety,
            IncidentEventType.ArmedConflictCollectiveViolence =>
                kind is OfficialServiceKind.Emergency
                    or OfficialServiceKind.Health
                    or OfficialServiceKind.CivilProtection
                    or OfficialServiceKind.PublicSafety
                    or OfficialServiceKind.SocialServices,
            IncidentEventType.DisasterImpactOngoing =>
                kind is OfficialServiceKind.Emergency
                    or OfficialServiceKind.FireAndRescue
                    or OfficialServiceKind.Health
                    or OfficialServiceKind.CivilProtection
                    or OfficialServiceKind.PublicSafety,
            IncidentEventType.PostDisasterBasicNeeds
                or IncidentEventType.PostDisasterReconstruction =>
                kind is OfficialServiceKind.SocialServices
                    or OfficialServiceKind.CivilProtection
                    or OfficialServiceKind.Emergency
                    or OfficialServiceKind.FireAndRescue,
            _ => false
        };

    public IReadOnlyCollection<ProviderNode> Nodes => _nodes.AsReadOnly();
    public IReadOnlyCollection<CapacityOffer> CapacityOffers => _capacityOffers.AsReadOnly();
    public IReadOnlyCollection<TransportOffer> TransportOffers => _transportOffers.AsReadOnly();

    public static Result<Provider> Register(Guid actorId, ProviderKind kind, string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return Result.Failure<Provider>(new Error("provider.name", "Display name is required."));
        if (!Enum.IsDefined(kind))
            return Result.Failure<Provider>(new Error("provider.kind", "Unknown provider kind."));
        return Result.Success(new Provider(Guid.NewGuid(), actorId, kind, displayName.Trim()));
    }

    public ProviderNode AddNode(string name, ServiceArea area, string? address = null)
    {
        var node = new ProviderNode(Guid.NewGuid(), name, area, address);
        _nodes.Add(node);
        return node;
    }

    public CapacityOffer PublishCapacity(
        Guid? nodeId, ResourceType resource, Capacity capacity,
        Schedule schedule, DateTimeOffset now, DateTimeOffset expiresAt,
        string? title = null, string? description = null, string? imageKey = null)
    {
        var offer = new CapacityOffer(Guid.NewGuid(), nodeId, resource, capacity, schedule, now, expiresAt,
            title, description, imageKey);
        _capacityOffers.Add(offer);
        Raise(new CapacityPublished(Id, offer.Id, resource, capacity.Available));
        return offer;
    }

    public TransportOffer PublishTransport(
        TransportMode mode, int passengerCapacity, int cargoCapacityKg,
        bool wheelchairAccessible, ServiceArea area, Schedule schedule)
    {
        var offer = new TransportOffer(
            Guid.NewGuid(), mode, passengerCapacity, cargoCapacityKg, wheelchairAccessible, area, schedule);
        _transportOffers.Add(offer);
        return offer;
    }

    public Result ReserveCapacity(Guid offerId, int quantity)
    {
        var offer = _capacityOffers.FirstOrDefault(o => o.Id == offerId);
        return offer is null
            ? Result.Failure(new Error("provider.offer_not_found", "Capacity offer not found."))
            : offer.Reserve(quantity);
    }

    public Result ReleaseCapacity(Guid offerId, int quantity)
    {
        var offer = _capacityOffers.FirstOrDefault(o => o.Id == offerId);
        return offer is null
            ? Result.Failure(new Error("provider.offer_not_found", "Capacity offer not found."))
            : offer.Release(quantity);
    }
}
