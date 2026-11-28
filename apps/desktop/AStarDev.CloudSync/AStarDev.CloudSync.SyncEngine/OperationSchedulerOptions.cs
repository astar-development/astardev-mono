namespace AStarDev.CloudSync.SyncEngine;

/// <summary>The <c>OperationScheduler</c> configuration section: how failures are retried and how often idle workers look for work. How many operations run at once follows the accounts with work and the <c>scheduler.extra-operations</c> setting instead.</summary>
public sealed class OperationSchedulerOptions
{
    /// <summary>Name of the configuration section these options bind to.</summary>
    public const string ConfigurationSection = "OperationScheduler";

    /// <summary>How many attempts an operation gets, the first included, before it is dead-lettered. Less than one is treated as one.</summary>
    public int MaxAttempts { get; set; } = 5;

    /// <summary>The wait after the first failed attempt; each further failure doubles it.</summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How long an idle worker waits before it looks for due operations again, and how often the number of workers is matched to the accounts with work and the extra budget.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);
}
