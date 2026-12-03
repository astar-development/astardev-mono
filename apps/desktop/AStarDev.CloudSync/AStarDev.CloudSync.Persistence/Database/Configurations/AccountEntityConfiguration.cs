using AStarDev.CloudSync.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class AccountEntityConfiguration : IEntityTypeConfiguration<AccountEntity>
{
    public void Configure(EntityTypeBuilder<AccountEntity> account)
    {
        account.ToTable("Accounts").HasKey(entity => entity.Id);
        account.Property(entity => entity.Status).HasConversion<string>().HasDefaultValue(AccountStatus.Connected);
        account.Property(entity => entity.MaxConcurrentOperations).HasDefaultValue(4);
        account.HasIndex(entity => new { entity.ProviderType, entity.AccountIdentifier }).IsUnique();
    }
}
