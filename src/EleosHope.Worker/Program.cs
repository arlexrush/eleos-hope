using System.Text.Json;
using EleosHope.Application;
using EleosHope.Application.Abstractions;
using EleosHope.Application.Common;
using Microsoft.Extensions.Configuration;
using EleosHope.Application.IntegrationEvents;
using EleosHope.Infrastructure;
using EleosHope.Infrastructure.Persistence;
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
        "(ConnectionStrings__EleosHope) or appsettings.Development.json for local work.");
var rabbitMq = builder.Configuration.GetConnectionString("RabbitMq");
if (string.IsNullOrWhiteSpace(rabbitMq))
    throw new InvalidOperationException(
        "ConnectionStrings:RabbitMq is not configured (amqp://user:pass@host:port). " +
        "Set it via environment (ConnectionStrings__RabbitMq); never commit production credentials.");

builder.Services.Configure<WorkerOptions>(builder.Configuration.GetSection("Worker"));
builder.Services.AddApplication();
builder.Services.AddInfrastructure(postgres);
// AddApplication registers slices that require an ICurrentActor; the Worker
// has no access tokens, so it acts as the coordinator itself. Without this
// registration DI validation fails at startup in Development.
builder.Services.AddSingleton<ICurrentActor, SystemCurrentActor>();
builder.Services.AddSingleton<INotificationChannel, LogNotificationChannel>();
builder.Services.AddHostedService<OutboxRelay>();
builder.Services.AddHostedService<DeadlineWatcher>();

const string queue = "eleos.integration-events";
builder.UseWolverine(opts =>
{
    opts.Discovery.IncludeAssembly(typeof(Program).Assembly);

    // Handlers take EleosHopeDbContext, whose EF registration is an opaque
    // factory; Wolverine 7 forbids service location by default and moves
    // every envelope to the error queue. Allow it explicitly.
    opts.CodeGeneration.AlwaysUseServiceLocationFor<EleosHopeDbContext>();

    opts.UseRabbitMq(rabbitMq).AutoProvision();
    opts.PublishMessage<CaseReported>().ToRabbitQueue(queue);
    opts.PublishMessage<CapacityPublished>().ToRabbitQueue(queue);
    opts.PublishMessage<CommitmentAccepted>().ToRabbitQueue(queue);
    opts.PublishMessage<CommitmentExpired>().ToRabbitQueue(queue);
    opts.PublishMessage<OutcomeRecorded>().ToRabbitQueue(queue);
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
