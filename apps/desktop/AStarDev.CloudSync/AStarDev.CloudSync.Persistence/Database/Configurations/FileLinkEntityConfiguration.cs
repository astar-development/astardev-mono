using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class FileLinkEntityConfiguration : IEntityTypeConfiguration<FileLinkEntity>
{
    public void Configure(EntityTypeBuilder<FileLinkEntity> link)
    {
        link.ToTable("FileLinks").HasKey(entity => new { entity.ItemId, entity.TermId });
        link.Property(entity => entity.Origin).HasConversion<string>();
        link.HasOne<ItemEntity>().WithMany().HasForeignKey(entity => entity.ItemId).OnDelete(DeleteBehavior.Cascade);
        link.HasOne<TermEntity>().WithMany().HasForeignKey(entity => entity.TermId).OnDelete(DeleteBehavior.Cascade);
        link.HasIndex(entity => new { entity.TermId, entity.ItemId });
    }
}
