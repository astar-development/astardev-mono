using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class ItemSnapshotEntityConfiguration : IEntityTypeConfiguration<ItemSnapshotEntity>
{
    public void Configure(EntityTypeBuilder<ItemSnapshotEntity> snapshot)
    {
        snapshot.ToTable("ItemSnapshots").HasKey(entity => entity.Id);
        snapshot.Property(entity => entity.SnapshotSource).HasConversion<string>();
        snapshot.HasOne<ItemEntity>().WithMany().HasForeignKey(entity => entity.ItemId).OnDelete(DeleteBehavior.Cascade);
        snapshot.HasIndex(entity => new { entity.ItemId, entity.SnapshotSource }).IsUnique();
    }
}
