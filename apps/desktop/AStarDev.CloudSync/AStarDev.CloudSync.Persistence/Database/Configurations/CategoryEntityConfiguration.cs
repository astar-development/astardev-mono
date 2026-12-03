using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class CategoryEntityConfiguration : IEntityTypeConfiguration<CategoryEntity>
{
    public void Configure(EntityTypeBuilder<CategoryEntity> category)
    {
        category.ToTable("Categories").HasKey(entity => entity.Id);
        category.Property(entity => entity.Name).UseCollation("NOCASE");
        category.HasIndex(entity => entity.Name).IsUnique();
    }
}
