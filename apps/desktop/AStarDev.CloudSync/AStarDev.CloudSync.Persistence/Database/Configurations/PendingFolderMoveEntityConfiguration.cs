using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class PendingFolderMoveEntityConfiguration : IEntityTypeConfiguration<PendingFolderMoveEntity>
{
    public void Configure(EntityTypeBuilder<PendingFolderMoveEntity> move)
    {
        move.ToTable("PendingFolderMoves").HasKey(entity => entity.Id);
        move.HasOne<SyncJobEntity>().WithMany().HasForeignKey(entity => entity.SyncJobId).OnDelete(DeleteBehavior.Cascade);
    }
}
