using AStarDev.FunctionalParadigm;
using AStarDev.Utilities;
using AStarDev.WallhavenScraper.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AStarDev.WallhavenScraper.Database;

/// <summary>Opens and migrates the scraper's SQLite database file.</summary>
/// <param name="path">The database file; its folder is created when it is migrated.</param>
internal sealed class ScraperDatabase(string path)
{
    /// <summary>The name of the scraper's folder under the user's config and state folders.</summary>
    public const string ApplicationName = "astardev-wallhaven-scraper";

    private const string FileName = "wallhaven-scraper.db";

    /// <summary>The database file in the scraper's settings folder, <c>~/.config/astardev-wallhaven-scraper/</c> on Linux. Creates the folder.</summary>
    public static string DefaultPath() => Path.Combine(ApplicationName.ApplicationDirectory(), FileName);

    /// <summary>A new context on the database file. The caller disposes it.</summary>
    public ScraperDbContext CreateContext() => new(new DbContextOptionsBuilder<ScraperDbContext>().UseSqlite($"Data Source={path}").Options);

    /// <summary>Creates the folder and the database when missing and applies every pending migration.</summary>
    /// <returns><see cref="Unit"/>; or a <see cref="ScraperError"/> when the database cannot be created or migrated.</returns>
    public Task<Result<Unit, ScraperError>> MigrateAsync(CancellationToken cancellationToken)
        => Try.RunAsync(async token =>
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            await using var context = CreateContext();
            await context.Database.MigrateAsync(token);

            return Unit.Instance;
        }, cancellationToken).ToResultAsync(exception => new ScraperError(exception.Message));
}

/// <summary>Lets <c>dotnet ef</c> build the model without starting the app.</summary>
internal sealed class ScraperDesignTimeDbContextFactory : IDesignTimeDbContextFactory<ScraperDbContext>
{
    /// <inheritdoc/>
    public ScraperDbContext CreateDbContext(string[] args) => new ScraperDatabase("design-time.db").CreateContext();
}
