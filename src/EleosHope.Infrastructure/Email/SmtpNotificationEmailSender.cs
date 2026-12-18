using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using EleosHope.Application.Abstractions;
using EleosHope.Domain.Notifications.Aggregates;
using EleosHope.Infrastructure.Persistence.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EleosHope.Infrastructure.Email;

/// <summary>
/// SMTP implementation of <see cref="INotificationEmailSender"/>. The
/// recipient address is the actor's registered Identity email (looked
/// up via the actor's subject id); the mail carries the same
/// data-minimal human summary as the inbox notice: public area only,
/// never an exact location, never identifying data of the person
/// affected. Plain text, Spanish, with a link to the configured public
/// base (tunnel in develop, eleoshope.org in production).
/// </summary>
public sealed class SmtpNotificationEmailSender(
    IActorRepository actors,
    AuthDbContext authDb,
    IOptions<EmailOptions> options,
    OAuthMailSession oauth,
    ILogger<SmtpNotificationEmailSender> logger) : INotificationEmailSender
{
    public async Task<bool> SendAsync(
        ActorNotification notification, CancellationToken cancellationToken = default)
    {
        var email = options.Value;
        if (!email.Enabled)
            return false;
        if (string.IsNullOrWhiteSpace(email.SmtpHost) ||
            string.IsNullOrWhiteSpace(email.FromAddress))
        {
            logger.LogWarning(
                "Email notifications enabled but SMTP host/from not configured; skipping mail for actor {RecipientActorId}.",
                notification.RecipientActorId);
            return false;
        }

        var actor = await actors.GetByIdAsync(notification.RecipientActorId, cancellationToken);
        if (actor is null)
            return false;
        var address = await authDb.Users
            .Where(u => u.Id.ToString() == actor.SubjectId)
            .Select(u => u.Email)
            .FirstOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(address))
        {
            logger.LogWarning(
                "Actor {RecipientActorId} has no registered email; notice stays inbox-only.",
                notification.RecipientActorId);
            return false;
        }

        using var message = new MailMessage
        {
            From = new MailAddress(email.FromAddress, email.FromName),
            Subject = EmailComposer.Subject(notification),
            Body = EmailComposer.Body(notification, actor.DisplayName, email.PublicBaseUrl),
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
        };
        message.To.Add(address);

        if (string.Equals(email.AuthMode, "OAuth2", StringComparison.OrdinalIgnoreCase))
        {
            // Kynakee-proven transport: MailKit, mandatory STARTTLS,
            // SASL XOAUTH2 with a silently acquired MSAL token. No
            // password authentication, no non-TLS fallback.
            var token = await oauth.GetAccessTokenAsync(cancellationToken);
            using var client = new MailKit.Net.Smtp.SmtpClient { Timeout = 60_000 };
            using var mime = MimeKit.MimeMessage.CreateFromMailMessage(message);
            await client.ConnectAsync(email.SmtpHost, email.SmtpPort,
                MailKit.Security.SecureSocketOptions.StartTls, cancellationToken);
            await client.AuthenticateAsync(
                new MailKit.Security.SaslMechanismOAuth2(email.OAuthUsername!, token),
                cancellationToken);
            await client.SendAsync(mime, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        else
        {
            using var smtp = new SmtpClient(email.SmtpHost, email.SmtpPort)
            {
                EnableSsl = email.UseSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network,
            };
            if (!string.IsNullOrWhiteSpace(email.SmtpUser))
                smtp.Credentials = new NetworkCredential(email.SmtpUser, email.SmtpPassword);
            await smtp.SendMailAsync(message, cancellationToken);
        }
        logger.LogInformation(
            "Notification email [{Kind}] sent for actor {RecipientActorId}.",
            notification.Kind, notification.RecipientActorId);
        return true;
    }
}

/// <summary>Human Spanish subject/body for a notice; pure and testable.</summary>
public static class EmailComposer
{
    public static string Subject(ActorNotification notification) =>
        $"Eleos Hope: {notification.Summary}";

    public static string Body(
        ActorNotification notification, string displayName, string publicBaseUrl)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Hola, {displayName}:");
        sb.AppendLine();
        sb.AppendLine(notification.Summary);
        if (!string.IsNullOrWhiteSpace(notification.PublicArea))
            sb.AppendLine($"Zona: {notification.PublicArea}");
        if (notification.ReservedQuantity is { } quantity)
            sb.AppendLine($"Cantidad reservada: {quantity}");
        foreach (var leg in Legs(notification.LegsJson))
            sb.AppendLine($"- {leg}");
        if (notification.ExpiresAt is { } expires)
            sb.AppendLine($"Responde antes de: {expires:yyyy-MM-dd HH:mm} UTC");
        sb.AppendLine();
        sb.AppendLine(
            "Abre tu agente y pregúntale por tus avisos de Eleos: ahí aceptas o " +
            "rechazas, nunca sin tu sí.");
        if (!string.IsNullOrWhiteSpace(publicBaseUrl))
            sb.AppendLine(publicBaseUrl.TrimEnd('/') + "/unirse");
        sb.AppendLine();
        sb.AppendLine("Eleos Hope, red de cuidado. Reportamos situaciones, no identidades.");
        return sb.ToString();
    }

    private static IEnumerable<string> Legs(string? legsJson)
    {
        if (string.IsNullOrWhiteSpace(legsJson))
            yield break;
        JsonDocument? doc = null;
        try { doc = JsonDocument.Parse(legsJson); }
        catch (JsonException) { yield break; }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                yield break;
            foreach (var leg in doc.RootElement.EnumerateArray())
            {
                var description = leg.TryGetProperty("description", out var d)
                    ? d.GetString() : null;
                if (string.IsNullOrWhiteSpace(description))
                    continue;
                var due = leg.TryGetProperty("dueAt", out var dueAt)
                    ? dueAt.GetString() : null;
                yield return string.IsNullOrWhiteSpace(due)
                    ? description
                    : $"{description} (antes de {due})";
            }
        }
    }
}
