using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class SyncJobEntityConfiguration : IEntityTypeConfiguration<SyncJobEntity>
{
    public void Configure(EntityTypeBuilder<SyncJobEntity> job)
    {
        job.ToTable("SyncJobs").HasKey(entity => entity.Id);
        job.Property(entity => entity.BootstrapMode).HasConversion<string>();
        job.HasOne<AccountEntity>().WithMany().HasForeignKey(entity => entity.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
