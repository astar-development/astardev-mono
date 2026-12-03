using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class ProviderStateEntityConfiguration : IEntityTypeConfiguration<ProviderStateEntity>
{
    public void Configure(EntityTypeBuilder<ProviderStateEntity> state)
    {
        state.ToTable("ProviderState").HasKey(entity => entity.SyncJobId);
        state.HasOne<SyncJobEntity>().WithOne().HasForeignKey<ProviderStateEntity>(entity => entity.SyncJobId).OnDelete(DeleteBehavior.Cascade);
    }
}
