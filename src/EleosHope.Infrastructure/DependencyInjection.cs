using EleosHope.Application.Abstractions;
using EleosHope.Infrastructure.Email;
using EleosHope.Infrastructure.Messaging;
using EleosHope.Infrastructure.Persistence;
using EleosHope.Infrastructure.Persistence.Auth;
using EleosHope.Infrastructure.Telegram;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace EleosHope.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers EF Core (PostgreSQL + PostGIS), repositories, unit of work,
    /// clock and the outbox publisher. ICurrentActor is registered by the Api
    /// host, where the access token is available.
    /// </summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<EleosHopeDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql => npgsql.UseNetTopologySuite())
                // The outbox relay's raw SQL already has ORDER BY ... LIMIT 1;
                // EF cannot see inside FromSqlRaw and warns falsely.
                .ConfigureWarnings(w => w.Ignore(
                    CoreEventId.RowLimitingOperationWithoutOrderByWarning)),
            // Singleton options: Wolverine codegen can then construct
            // handlers whose ports depend on the DbContext without service
            // location (scoped options are an opaque factory to it).
            optionsLifetime: ServiceLifetime.Singleton);

        // Identity + OpenIddict stores: same database, identity/openiddict schemas.
        // Singleton options too: the notification email sender depends on
        // this context and is reached from Wolverine handlers in the Worker,
        // so scoped options (an opaque factory) break handler codegen under
        // ServiceLocationPolicy.NotAllowed, exactly as with the main context.
        services.AddDbContext<AuthDbContext>(options =>
            options.UseNpgsql(connectionString)
                .ConfigureWarnings(w => w.Ignore(
                    CoreEventId.RowLimitingOperationWithoutOrderByWarning)),
            optionsLifetime: ServiceLifetime.Singleton);

        services.AddScoped<ICareCaseRepository, CareCaseRepository>();
        services.AddScoped<IProviderRepository, ProviderRepository>();
        services.AddScoped<ICommitmentRepository, CommitmentRepository>();
        services.AddScoped<IActorRepository, ActorRepository>();
        services.AddScoped<IAccountEmailLookup, EfAccountEmailLookup>();
        services.AddScoped<INotificationInbox, EfNotificationInbox>();
        services.AddScoped<IConfirmationAuditLog, EfConfirmationAuditLog>();
        services.AddScoped<ICaseUnificationAuditLog, EfCaseUnificationAuditLog>();
        services.AddScoped<IPatternDialogueLog, EfPatternDialogueLog>();
        services.AddScoped<IConsoleEmbedPassRepository, ConsoleEmbedPassRepository>();
        services.AddScoped<IExternalPredictionAlertRepository, ExternalPredictionAlertRepository>();
        services.AddSingleton<OAuthMailSession>();
        services.AddScoped<INotificationEmailSender, SmtpNotificationEmailSender>();
        // Telegram channel: typed HttpClient for the Bot API; hosts bind
        // TelegramOptions from the .env-fed "Telegram" section.
        // NOT a typed HttpClient: that registration is an opaque factory
        // and Wolverine cannot construct handlers reaching it (see
        // TelegramBotClient). Plain scoped registration instead.
        services.AddScoped<ITelegramBotClient, TelegramBotClient>();
        services.AddScoped<INotificationTelegramSender, TelegramNotificationSender>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IEventPublisher, OutboxEventPublisher>();
        services.AddScoped<IInboxStore, EfInboxStore>();
        services.AddScoped<IOutboxStore, EfOutboxStore>();
        services.AddSingleton<IClock, SystemClock>();
        return services;
    }
}
