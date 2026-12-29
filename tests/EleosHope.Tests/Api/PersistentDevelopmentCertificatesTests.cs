using EleosHope.Api.Security;
using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// Regression tests for the session invalidation of 2026-12-29:
/// every Api recreate killed the agent session (401) because the
/// Development signing/encryption certificates were ephemeral
/// (container user store, off every volume). Loading twice from the
/// same directory simulates a recreate: the certificate must be
/// the same, or tokens issued before the recreate stay unreadable
/// although they are stored in PostgreSQL.
/// </summary>
public sealed class PersistentDevelopmentCertificatesTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "eleos-cert-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void LoadOrCreate_SameCertificateAcrossRecreates()
    {
        using var first = PersistentDevelopmentCertificates.LoadOrCreate(_directory, "signing");
        // Simulated recreate: a fresh load from the persisted volume.
        using var second = PersistentDevelopmentCertificates.LoadOrCreate(_directory, "signing");

        Assert.Equal(first.Thumbprint, second.Thumbprint);
        Assert.True(second.HasPrivateKey);
        Assert.True(File.Exists(Path.Combine(_directory, "eleoshope-dev-signing.pfx")));
    }

    [Fact]
    public void LoadOrCreate_SigningAndEncryptionAreDifferentCertificates()
    {
        using var signing = PersistentDevelopmentCertificates.LoadOrCreate(_directory, "signing");
        using var encryption = PersistentDevelopmentCertificates.LoadOrCreate(_directory, "encryption");

        Assert.NotEqual(signing.Thumbprint, encryption.Thumbprint);
    }

    [Fact]
    public void ComposeAndDockerfile_PersistCertificatesOnVolumeOwnedByAppUser()
    {
        var compose = RepoFile("docker-compose.dev.yml");
        Assert.Contains("api-auth-certificates:/home/app/.aspnet/AuthCertificates", compose);
        Assert.Contains("AUTH_DEVELOPMENT_CERTIFICATE_DIRECTORY:-/home/app/.aspnet/AuthCertificates", compose);
        Assert.Contains("AUTH_DEVELOPMENT_CERTIFICATE_DIRECTORY=/home/app/.aspnet/AuthCertificates",
            RepoFile(".env.dev.example"));

        var dockerfile = RepoFile("Dockerfile");
        var mkdir = dockerfile.IndexOf("/home/app/.aspnet/AuthCertificates", StringComparison.Ordinal);
        var chown = dockerfile.IndexOf("chown -R $APP_UID /home/app/.aspnet", StringComparison.Ordinal);
        var user = dockerfile.IndexOf("USER $APP_UID", StringComparison.Ordinal);
        Assert.True(mkdir >= 0 && chown > mkdir && user > chown,
            "Dockerfile must create the certificates directory owned by $APP_UID before USER.");
    }

    [Fact]
    public void Program_NeverUsesEphemeralDevelopmentCertificates()
    {
        var program = RepoFile("src/EleosHope.Api/Program.cs");
        Assert.DoesNotContain("AddDevelopmentSigningCertificate()", program);
        Assert.DoesNotContain("AddDevelopmentEncryptionCertificate()", program);
        Assert.Contains("PersistentDevelopmentCertificates.LoadOrCreate", program);
    }

    private static string RepoFile(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Dockerfile")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, relativePath));
    }
}
