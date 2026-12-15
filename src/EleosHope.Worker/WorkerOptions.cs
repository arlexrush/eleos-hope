namespace EleosHope.Worker;

public sealed class WorkerOptions
{
    public int OutboxPollSeconds { get; set; } = 2;
    public int OutboxBatchSize { get; set; } = 50;
    public int OutboxMaxAttempts { get; set; } = 10;
    public int DeadlineCheckSeconds { get; set; } = 60;
}
