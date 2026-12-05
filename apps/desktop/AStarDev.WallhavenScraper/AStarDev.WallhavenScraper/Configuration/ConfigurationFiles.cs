using AStarDev.FunctionalParadigm;

namespace AStarDev.WallhavenScraper.Configuration;

/// <summary>Reads and writes configuration files, giving failures as values.</summary>
internal static class ConfigurationFiles
{
    /// <summary>The whole text of <paramref name="path"/>; or a <see cref="ScraperError"/> when it cannot be read.</summary>
    public static Task<Result<string, ScraperError>> ReadAsync(string path, CancellationToken cancellationToken)
        => Try.RunAsync(token => File.ReadAllTextAsync(path, token), cancellationToken).ToResultAsync(exception => new ScraperError(exception.Message));

    /// <summary>Writes <paramref name="text"/> to <paramref name="path"/>, replacing the file; or a <see cref="ScraperError"/> when it cannot be written.</summary>
    public static Task<Result<Unit, ScraperError>> WriteAsync(string path, string text, CancellationToken cancellationToken)
        => Try.RunAsync(async token =>
        {
            await File.WriteAllTextAsync(path, text, token);

            return Unit.Instance;
        }, cancellationToken).ToResultAsync(exception => new ScraperError(exception.Message));
}
