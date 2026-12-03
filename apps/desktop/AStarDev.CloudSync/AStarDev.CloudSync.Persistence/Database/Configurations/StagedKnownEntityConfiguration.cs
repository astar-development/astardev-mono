using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class StagedKnownEntityConfiguration : IEntityTypeConfiguration<StagedKnownEntity>
{
    public void Configure(EntityTypeBuilder<StagedKnownEntity> staged)
    {
        staged.ToTable("StagedKnownSnapshots").HasKey(entity => entity.OperationId);
        staged.HasOne<SyncJobEntity>().WithMany().HasForeignKey(entity => entity.SyncJobId).OnDelete(DeleteBehavior.Cascade);
    }
}
