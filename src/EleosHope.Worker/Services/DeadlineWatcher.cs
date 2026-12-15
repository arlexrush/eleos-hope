using EleosHope.Application.Features.Coordination;
using Microsoft.Extensions.Options;

namespace EleosHope.Worker.Services;

/// <summary>
/// Periodically expires proposed commitments whose deadline passed, releasing
/// their reserved capacity (see <see cref="ExpireCommitmentsHandler"/>). The
/// resulting CommitmentExpired events go through the outbox like everything
/// else, so the coordinator can re-invite another provider.
/// </summary>
public sealed class DeadlineWatcher(
    IServiceScopeFactory scopeFactory,
    IOptions<WorkerOptions> options,
    ILogger<DeadlineWatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(5, options.Value.DeadlineCheckSeconds));
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var handler = scope.ServiceProvider.GetRequiredService<ExpireCommitmentsHandler>();
                var result = await handler.HandleAsync(new ExpireCommitmentsCommand(), stoppingToken);
                if (result.IsSuccess && result.Value.Expired > 0)
                    logger.LogInformation("Expired {Count} commitments past deadline.", result.Value.Expired);
                else if (result.IsFailure)
                    logger.LogWarning("Deadline check failed: {Error}", result.Error.Message);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Deadline check failed; will retry next interval.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
