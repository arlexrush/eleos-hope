using System.Security.Cryptography;
using EleosHope.Application.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Identity.Client;

namespace EleosHope.Infrastructure.Email;

/// <summary>
/// MSAL session for the Outlook personal mailbox, ported from the
/// Kynakee-proven transport: delegated consent once via the
/// EleosHope.MailAuthorization tool (device code), silent acquisition
/// afterwards, scope https://outlook.office.com/SMTP.Send, tenant
/// "consumers", no client secret, no password fallback. The MSAL token
/// cache (refresh token included) is stored AES-GCM encrypted in a
/// file outside the repo; the 32-byte key lives only in the .env.
/// Reuses the same Microsoft app registration as Kynakee.
/// </summary>
public sealed class OAuthMailSession(IOptions<EmailOptions> options)
{
    public static readonly string[] Scopes = ["https://outlook.office.com/SMTP.Send"];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IPublicClientApplication? _app;

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var app = await AppAsync(cancellationToken);
        var accounts = await app.GetAccountsAsync();
        var account = accounts.FirstOrDefault(a =>
            string.Equals(a.Username, options.Value.OAuthUsername,
                StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(
                "Mail OAuth cache has no account for the configured mailbox; " +
                "run tools/EleosHope.MailAuthorization authorize once.");
        var result = await app.AcquireTokenSilent(Scopes, account)
            .ExecuteAsync(cancellationToken);
        return result.AccessToken;
    }

    /// <summary>Interactive device-code consent; used only by the tool.</summary>
    public async Task AuthorizeAsync(
        Func<DeviceCodeResult, Task> showCode, CancellationToken cancellationToken)
    {
        var app = await AppAsync(cancellationToken);
        var result = await app.AcquireTokenWithDeviceCode(Scopes, showCode)
            .ExecuteAsync(cancellationToken);
        if (!string.Equals(result.Account.Username, options.Value.OAuthUsername,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Authorized account does not match the configured mailbox.");
    }

    private async Task<IPublicClientApplication> AppAsync(CancellationToken ct)
    {
        if (_app is not null) return _app;
        await _gate.WaitAsync(ct);
        try
        {
            if (_app is not null) return _app;
            var email = options.Value;
            if (string.IsNullOrWhiteSpace(email.OAuthClientId) ||
                string.IsNullOrWhiteSpace(email.OAuthUsername) ||
                string.IsNullOrWhiteSpace(email.OAuthCachePath) ||
                string.IsNullOrWhiteSpace(email.OAuthCacheKey))
                throw new InvalidOperationException(
                    "Mail OAuth not configured: EMAIL_OAUTH_CLIENT_ID, " +
                    "EMAIL_OAUTH_USERNAME, EMAIL_OAUTH_CACHE_PATH and " +
                    "EMAIL_OAUTH_CACHE_KEY are required in the .env.");
            var key = Convert.FromBase64String(email.OAuthCacheKey);
            if (key.Length != 32)
                throw new InvalidOperationException(
                    "EMAIL_OAUTH_CACHE_KEY must be base64 of 32 bytes.");
            var app = PublicClientApplicationBuilder
                .Create(email.OAuthClientId)
                .WithTenantId(email.OAuthTenantId)
                .Build();
            app.UserTokenCache.SetBeforeAccess(args =>
            {
                if (File.Exists(email.OAuthCachePath))
                    args.TokenCache.DeserializeMsalV3(
                        Decrypt(File.ReadAllBytes(email.OAuthCachePath), key));
            });
            app.UserTokenCache.SetAfterAccess(args =>
            {
                if (!args.HasStateChanged) return;
                Directory.CreateDirectory(
                    Path.GetDirectoryName(Path.GetFullPath(email.OAuthCachePath))!);
                var tmp = email.OAuthCachePath + ".tmp";
                File.WriteAllBytes(tmp,
                    Encrypt(args.TokenCache.SerializeMsalV3(), key));
                File.Move(tmp, email.OAuthCachePath, overwrite: true);
            });
            _app = app;
            return app;
        }
        finally { _gate.Release(); }
    }

    // AES-GCM file format: nonce (12) || tag (16) || ciphertext.
    private static byte[] Encrypt(byte[] plain, byte[] key)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, plain, cipher, tag);
        return [.. nonce, .. tag, .. cipher];
    }

    private static byte[] Decrypt(byte[] data, byte[] key)
    {
        var plain = new byte[data.Length - 28];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain);
        return plain;
    }
}
