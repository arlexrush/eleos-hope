using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace EleosHope.Api.Security;

/// <summary>
/// Development signing/encryption certificates that survive Api
/// recreates (Arlex, 2026-12-29: every server update invalidated the
/// agent session with 401). OpenIddict's AddDevelopment*Certificate
/// keeps the certificate in the container user's certificate store,
/// which is not on any volume, so each recreate generated a new key
/// pair and every access/refresh token issued before it — although
/// stored in PostgreSQL — could no longer be decrypted or verified.
///
/// Here the self-signed certificate is generated once and persisted
/// as a PFX file in a configured directory (a named volume in
/// compose, AUTH_DEVELOPMENT_CERTIFICATE_DIRECTORY). Recreating the
/// container reloads the same certificate, so tokens and rotating
/// refresh tokens stay valid across updates. Production never uses
/// this: it loads the mounted certificates from configuration.
/// </summary>
public static class PersistentDevelopmentCertificates
{
    public static X509Certificate2 LoadOrCreate(string directory, string purpose)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);

        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"eleoshope-dev-{purpose}.pfx");
        if (File.Exists(path))
            return Load(path);

        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            $"CN=EleosHope development {purpose}",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            purpose == "signing"
                ? X509KeyUsageFlags.DigitalSignature
                : X509KeyUsageFlags.KeyEncipherment | X509KeyUsageFlags.DataEncipherment,
            true));
        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(5));

        // Write atomically: a half-written PFX from a killed start
        // must never be picked up as the persisted certificate.
        var bytes = certificate.Export(X509ContentType.Pfx);
        var tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(tempPath, bytes);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(tempPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        try
        {
            File.Move(tempPath, path);
        }
        catch (IOException) when (File.Exists(path))
        {
            // Another instance created it first: keep theirs, so all
            // instances share one certificate.
            File.Delete(tempPath);
        }
        return Load(path);
    }

    private static X509Certificate2 Load(string path) =>
        X509CertificateLoader.LoadPkcs12FromFile(
            path, password: null,
            X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);
}
