using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class OperationEntityConfiguration : IEntityTypeConfiguration<OperationEntity>
{
    public void Configure(EntityTypeBuilder<OperationEntity> operation)
    {
        operation.ToTable("Operations").HasKey(entity => entity.Id);
        operation.Property(entity => entity.Type).HasConversion<string>();
        operation.Property(entity => entity.Status).HasConversion<string>();
        operation.HasOne<SyncJobEntity>().WithMany().HasForeignKey(entity => entity.SyncJobId).OnDelete(DeleteBehavior.Cascade);
        operation.HasIndex(entity => new { entity.Status, entity.Priority, entity.CreatedUtc });
        operation.HasIndex(entity => new { entity.ItemId, entity.Status });
        operation.HasIndex(entity => new { entity.SyncJobId, entity.Status, entity.Priority, entity.CreatedUtc });
        // The finish-time index is an expression index EF cannot model; the migration AddOperationAgeIndexes creates it.
        operation.HasIndex(entity => entity.CreatedUtc);
    }
}
