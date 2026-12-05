using AStarDev.WallhavenScraper.Configuration;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.WallhavenScraper.Database;

/// <summary>The scraper's own SQLite database. It holds scraper data only: no file sizes, hashes or image dimensions; CloudSync owns files.</summary>
/// <param name="options">The SQLite connection options.</param>
internal sealed class ScraperDbContext(DbContextOptions<ScraperDbContext> options) : DbContext(options)
{
    /// <summary>The shadow key of the single settings row.</summary>
    public const string SettingsKey = "Id";

    /// <summary>The value of <see cref="SettingsKey"/> for the single settings row.</summary>
    public const int SettingsRow = 1;

    private const string PendingTagKey = "Id";

    public DbSet<ScraperSettings> Settings => Set<ScraperSettings>();

    public DbSet<SearchCategory> SearchCategories => Set<SearchCategory>();

    public DbSet<PersonCategory> PersonCategories => Set<PersonCategory>();

    public DbSet<FamousPerson> FamousPeople => Set<FamousPerson>();

    public DbSet<TagFlag> TagFlags => Set<TagFlag>();

    public DbSet<DownloadedWallpaper> DownloadedWallpapers => Set<DownloadedWallpaper>();

    public DbSet<IgnoredWallpaper> IgnoredWallpapers => Set<IgnoredWallpaper>();

    public DbSet<PendingTag> PendingTags => Set<PendingTag>();

    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ScraperSettings>(settings =>
        {
            settings.Property<int>(SettingsKey).ValueGeneratedNever();
            settings.HasKey(SettingsKey);
            settings.Property(row => row.ApiKey).HasConversion(key => key.Value, value => new ApiKey(value));
        });
        modelBuilder.Entity<SearchCategory>(category =>
        {
            category.HasKey(row => row.TagId);
            category.Property(row => row.TagId).HasConversion(id => id.Value, value => new WallhavenTagId(value)).ValueGeneratedNever();
        });
        modelBuilder.Entity<PersonCategory>(category =>
        {
            category.HasKey(row => row.Name);
            category.HasData(PersonCategoryDefaults.Names.Select(name => new PersonCategory(name)));
        });
        modelBuilder.Entity<FamousPerson>(person =>
        {
            person.HasKey(row => row.Name);
            person.HasData(FamousPeopleDefaults.Names.Select(name => new FamousPerson(name)));
        });
        modelBuilder.Entity<TagFlag>(flag =>
        {
            flag.HasKey(row => row.TagId);
            flag.Property(row => row.TagId).HasConversion(id => id.Value, value => new WallhavenTagId(value)).ValueGeneratedNever();
        });
        modelBuilder.Entity<DownloadedWallpaper>(wallpaper =>
        {
            wallpaper.HasKey(row => row.WallpaperId);
            wallpaper.Property(row => row.WallpaperId).HasConversion(id => id.Value, value => new WallpaperId(value));
        });
        modelBuilder.Entity<IgnoredWallpaper>(wallpaper =>
        {
            wallpaper.HasKey(row => row.WallpaperId);
            wallpaper.Property(row => row.WallpaperId).HasConversion(id => id.Value, value => new WallpaperId(value));
        });
        modelBuilder.Entity<PendingTag>(tag =>
        {
            tag.Property<long>(PendingTagKey).ValueGeneratedOnAdd();
            tag.HasKey(PendingTagKey);
            tag.HasIndex(row => row.LocalPath);
        });
    }
}
