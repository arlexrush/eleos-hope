using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EleosHope.Infrastructure.Persistence;

/// <summary>
/// Lets `dotnet ef` build the context without the Api host. The connection
/// string comes from ELEOSHOPE_CONNECTION_STRING; the fallback matches the
/// local docker-compose PostgreSQL/PostGIS for migration generation only.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<EleosHopeDbContext>
{
    public EleosHopeDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ELEOSHOPE_CONNECTION_STRING")
            ?? "Host=localhost;Port=15432;Database=eleoshope;Username=eleoshope;Password=change-me";

        var options = new DbContextOptionsBuilder<EleosHopeDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.UseNetTopologySuite())
            .Options;
        return new EleosHopeDbContext(options);
    }
}
