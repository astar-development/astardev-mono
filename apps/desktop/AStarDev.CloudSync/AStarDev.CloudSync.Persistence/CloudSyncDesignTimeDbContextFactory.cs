using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AStarDev.CloudSync.Persistence;

/// <summary>Lets <c>dotnet ef</c> create the CloudSync context without starting the daemon. Never used at runtime.</summary>
internal sealed class CloudSyncDesignTimeDbContextFactory : IDesignTimeDbContextFactory<CloudSyncDbContext>
{
    /// <inheritdoc/>
    public CloudSyncDbContext CreateDbContext(string[] args)
        => new(new DbContextOptionsBuilder<CloudSyncDbContext>().UseSqlite("Data Source=design-time-cloudsync.db").Options);
}
