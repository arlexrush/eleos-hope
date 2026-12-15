using EleosHope.Domain.Providers.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EleosHope.Infrastructure.Persistence.Configurations;

/// <summary>Shared owned-type mapping for provider value objects.</summary>
internal static class OwnedValueObjects
{
    public static void ConfigureServiceArea<T>(
        OwnedNavigationBuilder<T, ServiceArea> area, string columnPrefix)
        where T : class
    {
        area.Property(a => a.Center)
            .HasColumnName($"{columnPrefix}_center")
            .HasConversion(GeoPointConversion.Converter)
            .HasColumnType(GeoPointConversion.GeographyPointColumnType)
            .IsRequired();
        area.Property(a => a.RadiusKm)
            .HasColumnName($"{columnPrefix}_radius_km")
            .IsRequired();
    }

    public static void ConfigureSchedule<T>(
        OwnedNavigationBuilder<T, Schedule> schedule, string columnPrefix)
        where T : class
    {
        schedule.OwnsOne(s => s.Window, window =>
        {
            window.Property(w => w.StartsAt)
                .HasColumnName($"{columnPrefix}_starts_at").IsRequired();
            window.Property(w => w.EndsAt)
                .HasColumnName($"{columnPrefix}_ends_at").IsRequired();
        });
        schedule.Navigation(s => s.Window).IsRequired();
    }
}
