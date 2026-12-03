using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class TermEntityConfiguration : IEntityTypeConfiguration<TermEntity>
{
    public void Configure(EntityTypeBuilder<TermEntity> term)
    {
        term.ToTable("Terms").HasKey(entity => entity.Id);
        term.Property(entity => entity.Source).HasConversion<string>();
        term.Property(entity => entity.Status).HasConversion<string>();
        term.HasOne<CategoryEntity>().WithMany().HasForeignKey(entity => entity.CategoryId).OnDelete(DeleteBehavior.Restrict);
        term.HasIndex(entity => new { entity.CategoryId, entity.Text }).IsUnique();
    }
}
