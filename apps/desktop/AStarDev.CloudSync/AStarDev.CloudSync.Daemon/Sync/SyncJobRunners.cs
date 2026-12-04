using AStarDev.CloudSync.SyncEngine;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Everything that works on a sync job in the background, so whoever starts or stops that work takes it as one dependency.</summary>
/// <param name="Crawl">Crawls the job and processes its remote changes.</param>
/// <param name="Observation">Observes the job's local root.</param>
/// <param name="Scheduler">Runs the job's queued operations.</param>
internal sealed record SyncJobRunners(SyncRunner Crawl, LocalObservationRunner Observation, OperationScheduler Scheduler);
