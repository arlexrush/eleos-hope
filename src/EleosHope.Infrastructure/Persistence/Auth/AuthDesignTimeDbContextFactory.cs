using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EleosHope.Infrastructure.Persistence.Auth;

/// <summary>Lets `dotnet ef` build the auth context without the Api host.</summary>
public sealed class AuthDesignTimeDbContextFactory : IDesignTimeDbContextFactory<AuthDbContext>
{
    public AuthDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ELEOSHOPE_CONNECTION_STRING")
            ?? throw new InvalidOperationException(
                "ELEOSHOPE_CONNECTION_STRING is not set. Copy it from .env.dev " +
                "(the environment file is the single source of configuration).");

        var options = new DbContextOptionsBuilder<AuthDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new AuthDbContext(options);
    }
}
