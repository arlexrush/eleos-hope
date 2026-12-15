using EleosHope.Domain.SharedKernel.ValueObjects;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NetTopologySuite.Geometries;

namespace EleosHope.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the domain <see cref="GeoPoint"/> to a PostGIS geography point.
/// NetTopologySuite Point uses X = longitude, Y = latitude, SRID 4326 (WGS84).
/// </summary>
internal static class GeoPointConversion
{
    public const string GeographyPointColumnType = "geography(Point,4326)";

    public static readonly ValueConverter<GeoPoint, Point> Converter = new(
        geoPoint => new Point(geoPoint.Longitude, geoPoint.Latitude) { SRID = 4326 },
        point => GeoPoint.Create(point.Y, point.X).Value);
}
