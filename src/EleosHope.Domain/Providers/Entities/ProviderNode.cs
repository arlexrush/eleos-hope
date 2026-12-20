using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Providers.Entities;

/// <summary>Physical point from which a provider operates (church, centre, home base).</summary>
public sealed class ProviderNode : Entity<Guid>
{
    // For EF Core materialisation.
    private ProviderNode() { }

    internal ProviderNode(Guid id, string name, ServiceArea area, string? address = null) : base(id)
    {
        Name = name;
        Area = area;
        Address = address;
    }

    public string Name { get; private set; } = null!;
    /// <summary>Textual address of the offer's place (Arlex, 2026-12-20): locates the offer for logistics.</summary>
    public string? Address { get; private set; }
    public ServiceArea Area { get; private set; } = null!;
}
