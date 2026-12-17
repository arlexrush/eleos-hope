using Xunit;

namespace EleosHope.Tests.Api;

/// <summary>
/// Regression tests for the broken login of 2026-12-17: the
/// api-data-protection-keys named volume was created root-owned
/// because the mount directory did not exist in the image, and the
/// non-root app user could not write the first DataProtection key
/// ("Permission denied" on /account/login). The Dockerfile must
/// create the directory owned by $APP_UID before USER, and the
/// compose mount, the env default and that directory must agree.
/// </summary>
public sealed class DataProtectionVolumeTests
{
    private const string KeysPath = "/home/app/.aspnet/DataProtection-Keys";

    private static string RepoFile(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Dockerfile")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, relativePath));
    }

    [Fact]
    public void Dockerfile_CreatesKeysDirectoryOwnedByAppUserBeforeUser()
    {
        var dockerfile = RepoFile("Dockerfile");
        var mkdir = dockerfile.IndexOf($"mkdir -p {KeysPath}", StringComparison.Ordinal);
        var chown = dockerfile.IndexOf("chown -R $APP_UID /home/app/.aspnet", StringComparison.Ordinal);
        var user = dockerfile.IndexOf("USER $APP_UID", StringComparison.Ordinal);
        Assert.True(mkdir >= 0, "Dockerfile must create the DataProtection keys directory.");
        Assert.True(chown > mkdir, "The keys directory must be chowned to $APP_UID.");
        Assert.True(user > chown, "Ownership must be fixed before dropping to the non-root user.");
    }

    [Fact]
    public void Compose_MountsKeysVolumeAtTheConfiguredPath()
    {
        var compose = RepoFile("docker-compose.dev.yml");
        Assert.Contains($"api-data-protection-keys:{KeysPath}", compose);
        Assert.Contains($"DATA_PROTECTION_KEYS_PATH:-{KeysPath}", compose);
    }

    [Theory]
    [InlineData(".env.dev.example")]
    [InlineData(".env.prod.example")]
    public void EnvExample_KeysPathMatchesTheVolumeMount(string envExample)
    {
        Assert.Contains($"DATA_PROTECTION_KEYS_PATH={KeysPath}", RepoFile(envExample));
    }
}
