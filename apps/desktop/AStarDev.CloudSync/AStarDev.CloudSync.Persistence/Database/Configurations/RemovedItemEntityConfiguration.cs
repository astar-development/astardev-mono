using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class RemovedItemEntityConfiguration : IEntityTypeConfiguration<RemovedItemEntity>
{
    public void Configure(EntityTypeBuilder<RemovedItemEntity> removed) => removed.ToTable("RemovedItems").HasKey(entity => entity.ItemId);
}
