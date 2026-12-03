using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class FileSearchEntityConfiguration : IEntityTypeConfiguration<FileSearchEntity>
{
    public void Configure(EntityTypeBuilder<FileSearchEntity> file)
    {
        file.ToTable("FileSearch").HasKey(entity => entity.ItemId);
        file.Property(entity => entity.Name).UseCollation("NOCASE");
        file.Property(entity => entity.Category).UseCollation("NOCASE");
        file.HasOne<ItemEntity>().WithOne().HasForeignKey<FileSearchEntity>(entity => entity.ItemId).OnDelete(DeleteBehavior.Cascade);
        file.HasIndex(entity => new { entity.Name, entity.ItemId, entity.Size });
        file.HasIndex(entity => new { entity.Size, entity.ItemId, entity.Name });
        file.HasIndex(entity => new { entity.Uncategorised, entity.Category, entity.Name, entity.ItemId, entity.Size }, "IX_FileSearch_Category");
        file.HasIndex(entity => new { entity.Uncategorised, entity.Category, entity.Name, entity.ItemId, entity.Size }, "IX_FileSearch_CategoryDescending").IsDescending(false, true, true, true, false);
    }
}
