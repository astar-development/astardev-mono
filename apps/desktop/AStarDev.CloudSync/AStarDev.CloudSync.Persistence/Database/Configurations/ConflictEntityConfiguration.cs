using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class ConflictEntityConfiguration : IEntityTypeConfiguration<ConflictEntity>
{
    public void Configure(EntityTypeBuilder<ConflictEntity> conflict)
    {
        conflict.ToTable("Conflicts").HasKey(entity => entity.Id);
        conflict.Property(entity => entity.Type).HasConversion<string>();
        conflict.Property(entity => entity.Status).HasConversion<string>();
        conflict.HasOne<SyncJobEntity>().WithMany().HasForeignKey(entity => entity.SyncJobId).OnDelete(DeleteBehavior.Cascade);
        conflict.HasIndex(entity => new { entity.SyncJobId, entity.Status, entity.CreatedUtc });
        conflict.HasIndex(entity => new { entity.ItemId, entity.Type, entity.Status });
    }
}
