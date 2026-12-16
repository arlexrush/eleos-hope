using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EleosHope.Infrastructure.Persistence;

/// <summary>
/// Lets `dotnet ef` build the context without the Api host. The connection
/// string comes from ELEOSHOPE_CONNECTION_STRING; there is no fallback: .env.dev is the single source of configuration.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<EleosHopeDbContext>
{
    public EleosHopeDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ELEOSHOPE_CONNECTION_STRING")
            ?? throw new InvalidOperationException(
                "ELEOSHOPE_CONNECTION_STRING is not set. Copy it from .env.dev " +
                "(the environment file is the single source of configuration).");

        var options = new DbContextOptionsBuilder<EleosHopeDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.UseNetTopologySuite())
            .Options;
        return new EleosHopeDbContext(options);
    }
}
