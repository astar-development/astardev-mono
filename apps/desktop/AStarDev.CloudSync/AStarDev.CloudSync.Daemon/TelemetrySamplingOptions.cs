namespace AStarDev.CloudSync.Daemon;

/// <summary>The <c>Telemetry:Sampling</c> configuration section: how much routine telemetry reaches <c>telemetry.db</c>, so per-item logs and spans cannot fill the disk.</summary>
internal sealed class TelemetrySamplingOptions
{
    /// <summary>
    /// Stores the first and then every Nth log message at Information level or below and every Nth span that did not fail, counted per message or span name.
    /// Warnings, errors and failed spans are always stored. Defaults to 10; 1 or less stores everything.
    /// </summary>
    public int StoreEvery { get; set; } = 10;
}
