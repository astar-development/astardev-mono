using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class RemovedFolderEntityConfiguration : IEntityTypeConfiguration<RemovedFolderEntity>
{
    public void Configure(EntityTypeBuilder<RemovedFolderEntity> folder)
    {
        folder.ToTable("RemovedFolders").HasKey(entity => new { entity.SyncJobId, entity.Path });
        folder.HasOne<SyncJobEntity>().WithMany().HasForeignKey(entity => entity.SyncJobId).OnDelete(DeleteBehavior.Cascade);
    }
}
