using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.WallhavenScraper.Database;

/// <summary>Loads and saves the configuration the settings editor works on.</summary>
internal interface IScraperStore
{
    /// <summary>The stored configuration; <see cref="ScraperConfiguration.Empty"/>'s settings when none are saved yet.</summary>
    /// <returns>The configuration; or a <see cref="ScraperError"/> when the database cannot be read.</returns>
    Task<Result<ScraperConfiguration, ScraperError>> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Replaces the stored settings, search categories, person categories and famous people with <paramref name="configuration"/> in one transaction.</summary>
    /// <returns><see cref="Unit"/>; or a <see cref="ScraperError"/> when nothing was saved.</returns>
    Task<Result<Unit, ScraperError>> SaveAsync(ScraperConfiguration configuration, CancellationToken cancellationToken);
}

/// <summary>Keeps the configuration in the scraper's SQLite database.</summary>
/// <param name="database">Opens the database.</param>
internal sealed class ScraperStore(ScraperDatabase database) : IScraperStore
{
    /// <inheritdoc/>
    public Task<Result<ScraperConfiguration, ScraperError>> LoadAsync(CancellationToken cancellationToken)
        => Try.RunAsync(async token =>
        {
            await using var context = database.CreateContext();
            var settings = await context.Settings.AsNoTracking().SingleOrDefaultAsync(token) ?? ScraperConfiguration.Empty.Settings;
            var categories = await context.SearchCategories.AsNoTracking().ToListAsync(token);
            var people = await context.PersonCategories.AsNoTracking().Select(category => category.Name).ToListAsync(token);
            var famous = await context.FamousPeople.AsNoTracking().Select(person => person.Name).ToListAsync(token);

            return new ScraperConfiguration(settings, categories, people, famous);
        }, cancellationToken).ToResultAsync(exception => new ScraperError(exception.Message));

    /// <inheritdoc/>
    public Task<Result<Unit, ScraperError>> SaveAsync(ScraperConfiguration configuration, CancellationToken cancellationToken)
        => Try.RunAsync(async token =>
        {
            await using var context = database.CreateContext();
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            _ = await context.Settings.ExecuteDeleteAsync(token);
            _ = await context.SearchCategories.ExecuteDeleteAsync(token);
            _ = await context.PersonCategories.ExecuteDeleteAsync(token);
            _ = await context.FamousPeople.ExecuteDeleteAsync(token);
            context.Settings.Add(configuration.Settings).Property(ScraperDbContext.SettingsKey).CurrentValue = ScraperDbContext.SettingsRow;
            context.SearchCategories.AddRange(configuration.SearchCategories);
            context.PersonCategories.AddRange(configuration.PersonCategories.Distinct(StringComparer.Ordinal).Select(name => new PersonCategory(name)));
            context.FamousPeople.AddRange(configuration.FamousPeople.Distinct(StringComparer.Ordinal).Select(name => new FamousPerson(name)));
            _ = await context.SaveChangesAsync(token);
            await transaction.CommitAsync(token);

            return Unit.Instance;
        }, cancellationToken).ToResultAsync(exception => new ScraperError(exception.Message));
}
