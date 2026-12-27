using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class FileSearchEntityConfiguration : IEntityTypeConfiguration<FileSearchEntity>
{
    public void Configure(EntityTypeBuilder<FileSearchEntity> file)
    {
        file.ToTable("FileSearch").HasKey(entity => entity.ItemId);
        file.HasOne<ItemEntity>().WithOne().HasForeignKey<FileSearchEntity>(entity => entity.ItemId).OnDelete(DeleteBehavior.Cascade);
    }
}
