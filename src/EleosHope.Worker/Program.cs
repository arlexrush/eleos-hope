using System.Text.Json;
using EleosHope.Application;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using EleosHope.Application.Features.Coordination;
using Microsoft.Extensions.Configuration;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Infrastructure;
using EleosHope.Worker;
using EleosHope.Worker.Services;
using Wolverine;
using Wolverine.ErrorHandling;
using Wolverine.RabbitMQ;

var builder = Host.CreateApplicationBuilder(args);

var postgres = builder.Configuration.GetConnectionString("EleosHope");
if (string.IsNullOrWhiteSpace(postgres))
    throw new InvalidOperationException(
        "ConnectionStrings:EleosHope is not configured. Set it via environment " +
        "(ConnectionStrings__EleosHope) from the environment file (.env.dev / .env.prod).");
var rabbitMq = builder.Configuration.GetConnectionString("RabbitMq");
if (string.IsNullOrWhiteSpace(rabbitMq))
    throw new InvalidOperationException(
        "ConnectionStrings:RabbitMq is not configured (amqp://user:pass@host:port). " +
        "Set it via environment (ConnectionStrings__RabbitMq); never commit production credentials.");

builder.Services.Configure<WorkerOptions>(builder.Configuration.GetSection("Worker"));
// Email notifications (slice 2): every value comes from the .env file
// (Email__* environment variables mapped in compose / scripts).
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
// Telegram notifications: same .env pattern (Telegram__* variables).
builder.Services.Configure<TelegramOptions>(builder.Configuration.GetSection("Telegram"));
// Geographic coverage waves (Arlex, 2026-12-21): ETA thresholds and
// response window from the .env file (Coverage__* mapped in compose).
builder.Services.Configure<CoverageOptions>(builder.Configuration.GetSection("Coverage"));
builder.Services.AddApplication();
builder.Services.AddInfrastructure(postgres);
// AddApplication registers slices that require an ICurrentActor; the Worker
// has no access tokens, so it acts as the coordinator itself. Without this
// registration DI validation fails at startup in Development.
builder.Services.AddSingleton<ICurrentActor, SystemCurrentActor>();
builder.Services.AddScoped<INotificationChannel, InboxNotificationChannel>();
builder.Services.AddHostedService<OutboxRelay>();
builder.Services.AddHostedService<DeadlineWatcher>();

const string queue = "eleos.integration-events";
builder.UseWolverine(opts =>
{
    opts.Discovery.IncludeAssembly(typeof(Program).Assembly);

    // Handlers depend only on Application ports (IInboxStore, IClock) with
    // transparent registrations, so Wolverine's default
    // ServiceLocationPolicy.NotAllowed holds: no service-location escape
    // hatch for EF types is needed or allowed here.

    opts.UseRabbitMq(rabbitMq).AutoProvision();
    opts.PublishMessage<CaseReported>().ToRabbitQueue(queue);
    opts.PublishMessage<CapacityPublished>().ToRabbitQueue(queue);
    opts.PublishMessage<CommitmentProposed>().ToRabbitQueue(queue);
    opts.PublishMessage<CommitmentAccepted>().ToRabbitQueue(queue);
    opts.PublishMessage<CommitmentDeclined>().ToRabbitQueue(queue);
    opts.PublishMessage<CommitmentExpired>().ToRabbitQueue(queue);
    opts.PublishMessage<ResourceNearby>().ToRabbitQueue(queue);
    opts.PublishMessage<ResourceDepartureConfirmed>().ToRabbitQueue(queue);
    opts.PublishMessage<ResourceArrivalConfirmed>().ToRabbitQueue(queue);
    opts.PublishMessage<OutcomeRecorded>().ToRabbitQueue(queue);
    opts.PublishMessage<FamilyMemberVerificationRequested>().ToRabbitQueue(queue);
    opts.PublishMessage<FamilyMemberVerificationDecided>().ToRabbitQueue(queue);
    opts.PublishMessage<FamilyMemberVerificationAnnulled>().ToRabbitQueue(queue);
    opts.ListenToRabbitQueue(queue);

    // Permanent failures: straight to the dead-letter queue, no retries.
    opts.OnException<JsonException>().MoveToErrorQueue();
    opts.OnException<FormatException>().MoveToErrorQueue();
    // Transient failures: exponential-ish cooldown retries; a message that
    // exhausts them is dead-lettered by Wolverine instead of looping forever.
    // The window (~4 min cumulative) deliberately exceeds the inbox claim
    // lease (Worker:InboxLeaseSeconds, default 120s) so a redelivery that
    // found a crashed owner's claim retries after the lease expires and
    // takes it over instead of dead-lettering.
    opts.OnException<Exception>().RetryWithCooldown(
        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30),
        TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(120));
});

await builder.Build().RunAsync();
