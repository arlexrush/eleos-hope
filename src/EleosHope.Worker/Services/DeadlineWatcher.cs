using EleosHope.Application.Features.Cases;
using EleosHope.Application.Features.Coordination;
using EleosHope.Application.Features.Notifications;
using Microsoft.Extensions.Options;

namespace EleosHope.Worker.Services;

/// <summary>
/// Periodically expires proposed commitments whose deadline passed, releasing
/// their reserved capacity (see <see cref="ExpireCommitmentsHandler"/>). The
/// resulting CommitmentExpired events go through the outbox like everything
/// else, so the coordinator can re-invite another provider. The same tick
/// re-coordinates every active case as a recovery sweep (real failure
/// 2026-12-30): coordination normally triggers from integration events,
/// so one lost event or a Worker down at report time left a case with a
/// viable offer, no commitment and no notification, forever. The sweep is
/// idempotent — pending waves wait, declined offers are never retried,
/// and an offer expired unanswered is re-asked only when no untried
/// viable offer remains — so running it every interval only proposes
/// what events missed or what a later wave owes. The same tick
/// annuls second-member family verifications the first household
/// reporter did not answer within half an hour (Arlex,
/// 2027-01-01): that report is annulled entirely, summed
/// requirements included, and the second member is notified.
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

                var coordinator = scope.ServiceProvider.GetRequiredService<CoordinateCaseHandler>();
                var sweep = await coordinator.HandleActiveCasesAsync(stoppingToken);
                if (sweep.IsSuccess && sweep.Value > 0)
                    logger.LogInformation(
                        "Coverage recovery sweep proposed {Count} commitment(s) events had missed.",
                        sweep.Value);
                else if (sweep.IsFailure)
                    logger.LogWarning("Coverage recovery sweep failed: {Error}", sweep.Error.Message);

                // A proposed commitment whose notice never landed (event
                // dead-lettered, handler unconstructible, ...) gets its
                // proposal event re-emitted; the inbox dedupes by
                // commitment, so a late original delivery cannot double
                // the notice (real failure 2026-12-30).
                var annulments = scope.ServiceProvider
                    .GetRequiredService<AnnulExpiredFamilyVerificationsHandler>();
                var annulled = await annulments.HandleAsync(
                    new AnnulExpiredFamilyVerificationsCommand(), stoppingToken);
                if (annulled.IsSuccess && annulled.Value.Annulled > 0)
                    logger.LogInformation(
                        "Annulled {Count} second-member report(s) unanswered within half an hour.",
                        annulled.Value.Annulled);
                else if (annulled.IsFailure)
                    logger.LogWarning(
                        "Family verification annulment sweep failed: {Error}",
                        annulled.Error.Message);

                var notices = scope.ServiceProvider
                    .GetRequiredService<EnsureProposalNoticesHandler>();
                var recovered = await notices.HandleAsync(stoppingToken);
                if (recovered > 0)
                    logger.LogInformation(
                        "Proposal notice recovery re-emitted {Count} missing notice(s).",
                        recovered);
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
