using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class ItemEntityConfiguration : IEntityTypeConfiguration<ItemEntity>
{
    public void Configure(EntityTypeBuilder<ItemEntity> item)
    {
        item.ToTable("Items").HasKey(entity => entity.Id);
        item.Property(entity => entity.ItemType).HasConversion<string>();
        item.HasOne<SyncJobEntity>().WithMany().HasForeignKey(entity => entity.SyncJobId).OnDelete(DeleteBehavior.Cascade);
        item.HasOne<ItemEntity>().WithMany().HasForeignKey(entity => entity.ParentItemId).OnDelete(DeleteBehavior.Restrict);
        item.HasIndex(entity => new { entity.SyncJobId, entity.RemoteItemId });
        item.HasIndex(entity => new { entity.SyncJobId, entity.LocalPath });
        item.HasIndex(entity => new { entity.SyncJobId, entity.IsOnDisk });
        item.HasIndex(entity => new { entity.SyncJobId, entity.UnlinkedParentRemoteItemId }).HasFilter("UnlinkedParentRemoteItemId IS NOT NULL");
    }
}
