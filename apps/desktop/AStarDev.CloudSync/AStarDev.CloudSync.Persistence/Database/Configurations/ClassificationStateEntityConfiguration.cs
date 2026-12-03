using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class ClassificationStateEntityConfiguration : IEntityTypeConfiguration<ClassificationStateEntity>
{
    public void Configure(EntityTypeBuilder<ClassificationStateEntity> state)
        => state.ToTable("ClassificationState").HasKey(entity => entity.Name);
}
