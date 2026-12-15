namespace EleosHope.Worker;

public sealed class WorkerOptions
{
    public int OutboxPollSeconds { get; set; } = 2;
    public int OutboxBatchSize { get; set; } = 50;
    public int OutboxMaxAttempts { get; set; } = 10;
    public int DeadlineCheckSeconds { get; set; } = 60;
    /// <summary>
    /// Inbox claim lease: a claim older than this without completion is
    /// assumed crashed and can be taken over by a redelivery. Must stay well
    /// below the total Wolverine cooldown retry window in Program.cs.
    /// </summary>
    public int InboxLeaseSeconds { get; set; } = 120;
}
