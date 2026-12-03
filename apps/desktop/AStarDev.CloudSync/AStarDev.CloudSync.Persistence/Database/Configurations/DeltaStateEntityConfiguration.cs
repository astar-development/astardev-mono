using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class DeltaStateEntityConfiguration : IEntityTypeConfiguration<DeltaStateEntity>
{
    public void Configure(EntityTypeBuilder<DeltaStateEntity> state)
    {
        state.ToTable("DeltaStates").HasKey(entity => new { entity.SyncJobId, entity.RemoteRootId });
        state.HasOne<SyncScopeEntity>().WithOne().HasForeignKey<DeltaStateEntity>(entity => new { entity.SyncJobId, entity.RemoteRootId }).OnDelete(DeleteBehavior.Cascade);
    }
}
