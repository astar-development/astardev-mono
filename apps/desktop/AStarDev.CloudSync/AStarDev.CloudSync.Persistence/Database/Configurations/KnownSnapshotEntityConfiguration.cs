using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class KnownSnapshotEntityConfiguration : IEntityTypeConfiguration<KnownSnapshotEntity>
{
    public void Configure(EntityTypeBuilder<KnownSnapshotEntity> known)
    {
        known.ToTable("KnownSnapshots").HasKey(entity => entity.ItemId);
        known.HasOne<SyncJobEntity>().WithMany().HasForeignKey(entity => entity.SyncJobId).OnDelete(DeleteBehavior.Cascade);
        known.HasIndex(entity => entity.SyncJobId);
        known.HasIndex(entity => new { entity.SyncJobId, entity.Path });
    }
}
