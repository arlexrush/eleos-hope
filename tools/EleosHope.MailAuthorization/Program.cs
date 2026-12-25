using EleosHope.Application.Abstractions;
using EleosHope.Infrastructure.Email;
using Microsoft.Extensions.Options;

// One-time delegated consent for the Eleos mail OAuth2 transport
// (same Microsoft app registration as Kynakee). Reads EMAIL_OAUTH_*
// from the process environment only; never prints tokens or secrets.
// Usage: dotnet run --project tools/EleosHope.MailAuthorization -- authorize
if (args.Length != 1 || args[0] != "authorize")
{
    Console.WriteLine("Usage: EleosHope.MailAuthorization authorize");
    Console.WriteLine("Set EMAIL_OAUTH_CLIENT_ID, EMAIL_OAUTH_USERNAME,");
    Console.WriteLine("EMAIL_OAUTH_CACHE_PATH (host path to mail.cache) and");
    Console.WriteLine("EMAIL_OAUTH_CACHE_KEY (base64 32 bytes) first.");
    return args.Length == 0 ? 0 : 2;
}

var options = Options.Create(new EmailOptions
{
    AuthMode = "OAuth2",
    OAuthClientId = Environment.GetEnvironmentVariable("EMAIL_OAUTH_CLIENT_ID"),
    OAuthTenantId = Environment.GetEnvironmentVariable("EMAIL_OAUTH_TENANT_ID") ?? "consumers",
    OAuthUsername = Environment.GetEnvironmentVariable("EMAIL_OAUTH_USERNAME"),
    OAuthCachePath = Environment.GetEnvironmentVariable("EMAIL_OAUTH_CACHE_PATH"),
    OAuthCacheKey = Environment.GetEnvironmentVariable("EMAIL_OAUTH_CACHE_KEY"),
});
var session = new OAuthMailSession(options);
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
await session.AuthorizeAsync(code =>
{
    Console.WriteLine(code.Message);
    return Task.CompletedTask;
}, timeout.Token);
Console.WriteLine("Consent saved to the encrypted cache. No mail was sent.");
return 0;
