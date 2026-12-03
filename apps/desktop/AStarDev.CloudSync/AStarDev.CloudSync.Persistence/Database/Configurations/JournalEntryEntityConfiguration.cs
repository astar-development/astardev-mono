using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AStarDev.CloudSync.Persistence;

internal sealed class JournalEntryEntityConfiguration : IEntityTypeConfiguration<JournalEntryEntity>
{
    public void Configure(EntityTypeBuilder<JournalEntryEntity> entry)
    {
        entry.ToTable("EventJournal").HasKey(entity => entity.Id);
        entry.HasIndex(entity => new { entity.AggregateId, entity.OccurredUtc });
        entry.HasIndex(entity => new { entity.EventType, entity.OccurredUtc });
    }
}
