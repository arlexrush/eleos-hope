using EleosHope.Domain.Providers.ValueObjects;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Providers.Entities;

/// <summary>Physical point from which a provider operates (church, centre, home base).</summary>
public sealed class ProviderNode : Entity<Guid>
{
    // For EF Core materialisation.
    protected ProviderNode() { }

    internal ProviderNode(Guid id, string name, ServiceArea area) : base(id)
    {
        Name = name;
        Area = area;
    }

    public string Name { get; private set; } = null!;
    public ServiceArea Area { get; private set; } = null!;
}
