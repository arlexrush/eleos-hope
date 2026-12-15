namespace EleosHope.Worker.Services;

/// <summary>
/// Hook for notifying people/churches about integration events. The pilot
/// implementation only logs; real channels (email, push, agent inbox) plug
/// in here without touching the handlers. Never include exact locations.
/// </summary>
public interface INotificationChannel
{
    Task NotifyAsync(string kind, string summary, CancellationToken cancellationToken = default);
}

public sealed class LogNotificationChannel(ILogger<LogNotificationChannel> logger) : INotificationChannel
{
    public Task NotifyAsync(string kind, string summary, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Notification [{Kind}] {Summary}", kind, summary);
        return Task.CompletedTask;
    }
}
