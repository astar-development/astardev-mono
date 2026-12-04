using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Where one job's operation runs: the local folder and the provider account whose drive it syncs.</summary>
/// <param name="Job">The job, whose local root folder the operation works in.</param>
/// <param name="AccountIdentifier">The provider's id for the job's account.</param>
internal sealed record JobTarget(SyncJob Job, string AccountIdentifier)
{
    /// <summary>The job's local root folder.</summary>
    public string Root => Job.LocalRootPath;
}
