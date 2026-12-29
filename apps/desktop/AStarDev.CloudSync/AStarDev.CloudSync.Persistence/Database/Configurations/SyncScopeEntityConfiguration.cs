using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class SyncScopeEntityConfiguration : IEntityTypeConfiguration<SyncScopeEntity>
{
    public void Configure(EntityTypeBuilder<SyncScopeEntity> scope)
    {
        scope.ToTable("SyncScopes").HasKey(entity => new { entity.SyncJobId, entity.RemoteRootId });
        scope.Property(entity => entity.IsExcluded).HasDefaultValue(false);
        scope.Property(entity => entity.IsFile).HasDefaultValue(false);
        scope.HasOne<SyncJobEntity>().WithMany().HasForeignKey(entity => entity.SyncJobId).OnDelete(DeleteBehavior.Cascade);
    }
}
