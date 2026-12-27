using AStarDev.CloudSync.IPC;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>The photo and file manager's own SQLite database: what it knows about photos that CloudSync does not. It never holds CloudSync's state.</summary>
/// <param name="options">The SQLite connection options.</param>
internal sealed class PhotoIndexDbContext(DbContextOptions<PhotoIndexDbContext> options) : DbContext(options)
{
    internal string OperationName { get; set; } = "Unknown";

    internal bool UsesDeferredTransaction { get; set; }

    /// <summary>How the database works out <see cref="Photo.TimelineDate"/>; dates are stored as <c>yyyy-MM-dd HH:mm:ss</c> text, so they compare as text.</summary>
    internal const string TimelineDateSql = "COALESCE(DateOverride, CASE WHEN DateTakenEstimated = 0 AND DateTaken >= '1990-01-01' THEN DateTaken END)";

    /// <summary>The column that numbers a term for <see cref="FileTag.TermKey"/>; a database trigger fills it.</summary>
    internal const string TermKey = "TermKey";

    /// <summary>The photos and videos. Other files are in the table too: <c>IgnoreQueryFilters</c> shows them, and raw SQL always sees them.</summary>
    public DbSet<Photo> Photos => Set<Photo>();

    public DbSet<PhotoIndexSetting> Settings => Set<PhotoIndexSetting>();

    public DbSet<PhotoIndexSyncState> SyncState => Set<PhotoIndexSyncState>();

    public DbSet<SimilarPair> SimilarPairs => Set<SimilarPair>();

    public DbSet<DuplicateDecision> DuplicateDecisions => Set<DuplicateDecision>();

    public DbSet<PhotoMark> PhotoMarks => Set<PhotoMark>();

    public DbSet<PhotoEmbedding> PhotoEmbeddings => Set<PhotoEmbedding>();

    public DbSet<PhotoFace> Faces => Set<PhotoFace>();

    /// <summary>The people the faces are grouped into.</summary>
    public DbSet<Person> People => Set<Person>();

    /// <summary>The people's names each photo is tagged with.</summary>
    public DbSet<PersonTag> PersonTags => Set<PersonTag>();

    public DbSet<PhotoTag> PhotoTags => Set<PhotoTag>();

    /// <summary>The events photos are grouped into.</summary>
    public DbSet<PhotoEvent> Events => Set<PhotoEvent>();

    /// <summary>The trips events are grouped into.</summary>
    public DbSet<PhotoTrip> Trips => Set<PhotoTrip>();

    /// <summary>The albums.</summary>
    public DbSet<Album> Albums => Set<Album>();

    /// <summary>Photos added to or left out of albums by hand.</summary>
    public DbSet<AlbumItem> AlbumItems => Set<AlbumItem>();

    /// <summary>The categories terms belong to.</summary>
    public DbSet<Category> Categories => Set<Category>();

    /// <summary>The terms files are tagged with.</summary>
    public DbSet<Term> Terms => Set<Term>();

    /// <summary>The terms on each file, of every kind.</summary>
    public DbSet<FileTag> FileTags => Set<FileTag>();

    /// <summary>What search and the statistics read of each file, of every kind. Database triggers write it.</summary>
    public DbSet<SearchableFile> SearchableFiles => Set<SearchableFile>();

    /// <summary>How many files each term is on; terms on none are left out.</summary>
    internal IQueryable<TermFileCount> TermFileCounts()
        => FileTags.GroupBy(tag => tag.TermKey).Select(tags => new { tags.Key, Count = tags.Count() })
            .Join(Terms, tags => tags.Key, term => EF.Property<long>(term, TermKey), (tags, term) => new TermFileCount(term.Id, tags.Count));

    /// <inheritdoc/>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite cannot compare or order DateTimeOffset text; a number can.
        _ = configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        _ = configurationBuilder.Properties<ProcessingState>().HaveConversion<string>();
        _ = configurationBuilder.Properties<TagReview>().HaveConversion<string>();
        _ = configurationBuilder.Properties<FileKind>().HaveConversion<string>();
        _ = configurationBuilder.Properties<TermSource>().HaveConversion<string>();
        _ = configurationBuilder.Properties<TermStatus>().HaveConversion<string>();
        _ = configurationBuilder.Properties<TagOrigin>().HaveConversion<string>();
    }

    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        _ = modelBuilder.Entity<Photo>(photo =>
        {
            // A trigger numbers a new row, and RETURNING answers before a trigger has run.
            _ = photo.ToTable("Photos", table => table.UseSqlReturningClause(false)).HasKey(row => row.ItemId);
            _ = photo.Property(row => row.ItemId).ValueGeneratedNever();
            _ = photo.Property(row => row.FileKey).HasDefaultValue(0L);
            _ = photo.HasQueryFilter(row => row.Kind != FileKind.Other);
            // The filter is part of every count, so the indexes that answer counts hold the kind; without it each count reads every row.
            _ = photo.HasIndex(row => row.Kind);
            _ = photo.HasIndex(row => row.ListedInRun);
            _ = photo.HasIndex(row => row.MetadataState);
            _ = photo.HasIndex(row => new { row.PerceptualHashState, row.HashVersion });
            // Lets the exact duplicate query drop sizes and hashes that occur once without reading a row.
            _ = photo.HasIndex(row => new { row.Size, row.LocalHash });
            // Serves the photo grid's keyset pages: newest taken first, item id breaking ties.
            _ = photo.HasIndex(row => new { row.DateTaken, row.ItemId }).IsDescending(true, false);
            // A virtual generated column, so every writer of DateTaken keeps it right; its index serves the timeline's buckets and pages.
            _ = photo.Property(row => row.TimelineDate).HasComputedColumnSql(PhotoIndexDbContext.TimelineDateSql, stored: false);
            _ = photo.HasIndex(row => new { row.TimelineDate, row.ItemId, row.Kind }).IsDescending(true, false, false);
            // Lets the similar photos refresh find the few photos to pair again without reading every row.
            _ = photo.HasIndex(row => row.PairsFound);
            _ = photo.HasIndex(row => new { row.ClipState, row.ClipVersion });
            _ = photo.HasIndex(row => new { row.FaceState, row.FaceVersion });
            _ = photo.HasIndex(row => new { row.QualityState, row.QualityVersion });
            _ = photo.Property(row => row.ScreenshotRule).HasConversion<string>();
            _ = photo.HasIndex(row => row.ScreenshotChecked);
            _ = photo.HasIndex(row => row.ScreenshotRule);
            _ = photo.HasIndex(row => new { row.IsVideo, row.MetadataState });
            _ = photo.HasIndex(row => new { row.EventId, row.Kind });
            _ = photo.HasIndex(row => row.EventChecked);
            _ = photo.HasIndex(row => new { row.ClipState, row.TagVocabulary });
            // Holds only the few files still to classify.
            _ = photo.HasIndex(row => row.ItemId, "IX_Photos_ClassificationPending").HasFilter("ClassificationPending");
        });
        _ = modelBuilder.Entity<Category>(category =>
        {
            _ = category.ToTable("Categories").HasKey(row => row.Id);
            _ = category.Property(row => row.Id).ValueGeneratedNever();
            _ = category.Property(row => row.Name).UseCollation("NOCASE");
            _ = category.HasIndex(row => row.Name).IsUnique();
        });
        _ = modelBuilder.Entity<Term>(term =>
        {
            _ = term.ToTable("Terms", table => table.UseSqlReturningClause(false)).HasKey(row => row.Id);
            _ = term.Property(row => row.Id).ValueGeneratedNever();
            // Outside the record, so terms still compare by what the user sees.
            _ = term.Property<long>(TermKey).HasDefaultValue(0L);
            _ = term.HasIndex(row => new { row.CategoryId, row.Text }).IsUnique();
            _ = term.HasOne<Category>().WithMany().HasForeignKey(row => row.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });
        _ = modelBuilder.Entity<FileTag>(tag =>
        {
            // WITHOUT ROWID, which EF cannot express: a migration that rebuilds the table must say so again.
            _ = tag.ToTable("FileTags").HasKey(row => new { row.FileKey, row.TermKey });
            // Serves the files of a term and the file counts.
            _ = tag.HasIndex(row => new { row.TermKey, row.FileKey });
            _ = tag.HasOne<Photo>().WithMany().HasForeignKey(row => row.FileKey).HasPrincipalKey(photo => photo.FileKey).OnDelete(DeleteBehavior.Cascade);
            _ = tag.HasOne(row => row.Term).WithMany().HasForeignKey(row => row.TermKey).HasPrincipalKey(TermKey).OnDelete(DeleteBehavior.Cascade);
        });
        _ = modelBuilder.Entity<SearchableFile>(file =>
        {
            _ = file.ToTable("FileSearch").HasKey(row => row.ItemId);
            _ = file.Property(row => row.ItemId).ValueGeneratedNever();
            _ = file.Property(row => row.Name).UseCollation("NOCASE");
            _ = file.Property(row => row.Category).UseCollation("NOCASE");
            _ = file.HasOne<Photo>().WithOne().HasForeignKey<SearchableFile>(row => row.ItemId).OnDelete(DeleteBehavior.Cascade);
            // One index per order, each holding the kind because a search is for photos only unless told otherwise.
            _ = file.HasIndex(row => new { row.Name, row.ItemId, row.Kind });
            _ = file.HasIndex(row => new { row.Size, row.ItemId, row.Kind });
            _ = file.HasIndex(row => new { row.ModifiedUtc, row.ItemId, row.Kind });
            _ = file.HasIndex(row => new { row.Uncategorised, row.Category, row.Name, row.ItemId, row.Kind }, "IX_FileSearch_Category");
            _ = file.HasIndex(row => new { row.Uncategorised, row.Category, row.Name, row.ItemId, row.Kind }, "IX_FileSearch_CategoryDescending").IsDescending(false, true, true, true, false);
            _ = file.HasIndex(row => new { row.AccountId, row.Kind });
            _ = file.HasIndex(row => row.FileKey);
        });
        _ = modelBuilder.Entity<PhotoEvent>().HasIndex(photoEvent => photoEvent.Start);
        _ = modelBuilder.Entity<PhotoEvent>().HasIndex(photoEvent => photoEvent.TripId);
        _ = modelBuilder.Entity<PhotoTrip>().HasIndex(trip => trip.Start);
        _ = modelBuilder.Entity<AlbumItem>().HasKey(item => new { item.AlbumId, item.ItemId });
        _ = modelBuilder.Entity<PhotoTag>(tag =>
        {
            _ = tag.ToTable("PhotoTags").HasKey(row => new { row.ItemId, row.Category, row.Term });
            // Serves the review screen, lowest score first.
            _ = tag.HasIndex(row => row.Score);
            _ = tag.HasOne<Photo>().WithMany().HasForeignKey(row => row.ItemId).OnDelete(DeleteBehavior.Cascade);
        });
        _ = modelBuilder.Entity<PhotoFace>(face =>
        {
            _ = face.ToTable("Faces").HasKey(row => row.Id);
            _ = face.Property(row => row.Id).ValueGeneratedNever();
            _ = face.HasIndex(row => row.ItemId);
            _ = face.HasIndex(row => row.PersonId);
            _ = face.HasOne<Photo>().WithMany().HasForeignKey(row => row.ItemId).OnDelete(DeleteBehavior.Cascade);
            _ = face.HasOne<Person>().WithMany().HasForeignKey(row => row.PersonId).OnDelete(DeleteBehavior.SetNull);
        });
        _ = modelBuilder.Entity<PersonTag>(tag =>
        {
            _ = tag.ToTable("PersonTags").HasKey(row => new { row.ItemId, row.Name });
            _ = tag.HasOne<Photo>().WithMany().HasForeignKey(row => row.ItemId).OnDelete(DeleteBehavior.Cascade);
        });
        _ = modelBuilder.Entity<Person>(person =>
        {
            _ = person.ToTable("People").HasKey(row => row.Id);
            _ = person.Property(row => row.Id).ValueGeneratedNever();
        });
        _ = modelBuilder.Entity<PhotoEmbedding>(embedding =>
        {
            _ = embedding.ToTable("PhotoEmbeddings").HasKey(row => row.ItemId);
            _ = embedding.Property(row => row.ItemId).ValueGeneratedNever();
            _ = embedding.HasOne<Photo>().WithOne().HasForeignKey<PhotoEmbedding>(row => row.ItemId).OnDelete(DeleteBehavior.Cascade);
        });
        _ = modelBuilder.Entity<SimilarPair>(pair =>
        {
            _ = pair.ToTable("SimilarPairs").HasKey(row => new { row.FirstItemId, row.SecondItemId });
            _ = pair.HasIndex(row => row.SecondItemId);
        });
        _ = modelBuilder.Entity<DuplicateDecision>().ToTable("DuplicateDecisions").HasKey(row => row.SetKey);
        _ = modelBuilder.Entity<PhotoMark>(mark =>
        {
            _ = mark.ToTable("PhotoMarks").HasKey(row => row.ItemId);
            _ = mark.Property(row => row.ItemId).ValueGeneratedNever();
        });
        _ = modelBuilder.Entity<PhotoIndexSetting>().ToTable("Settings").HasKey(row => row.Key);
        _ = modelBuilder.Entity<PhotoIndexSyncState>(state =>
        {
            _ = state.ToTable("SyncState").HasKey(row => row.Id);
            _ = state.Property(row => row.Id).ValueGeneratedNever();
        });
    }
}
