using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Dashboard;

/// <summary>Progress and throughput for the current sync.</summary>
/// <param name="ItemsAnalysed">Items analysed so far.</param>
/// <param name="ItemsTotal">Items to analyse in total; never below <paramref name="ItemsAnalysed"/> for a sensible display. None while unknown.</param>
/// <param name="Stage">The pipeline stage running now; earlier stages show as done, later ones as pending. None before any sync has run: every stage is pending and none is current.</param>
/// <param name="ItemsPerSecond">Current throughput, kept fractional so a slow queue does not read as zero. None while unknown.</param>
/// <param name="EstimatedRemaining">Estimated time left, shown in whole minutes. None while unknown.</param>
internal sealed record SyncStatistics(long ItemsAnalysed, Option<long> ItemsTotal, Option<ReconciliationStage> Stage, Option<double> ItemsPerSecond, Option<TimeSpan> EstimatedRemaining);
