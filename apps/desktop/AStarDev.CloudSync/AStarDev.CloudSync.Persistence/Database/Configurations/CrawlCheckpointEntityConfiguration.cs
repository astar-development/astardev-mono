using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class CrawlCheckpointEntityConfiguration : IEntityTypeConfiguration<CrawlCheckpointEntity>
{
    public void Configure(EntityTypeBuilder<CrawlCheckpointEntity> checkpoint)
    {
        checkpoint.ToTable("CrawlCheckpoints").HasKey(entity => new { entity.SyncJobId, entity.RemoteRootId });
        checkpoint.HasOne<SyncScopeEntity>().WithOne().HasForeignKey<CrawlCheckpointEntity>(entity => new { entity.SyncJobId, entity.RemoteRootId }).OnDelete(DeleteBehavior.Cascade);
    }
}
