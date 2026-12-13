using System.Text.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>
/// How the window looks, kept in a small JSON file beside the database and never in the configuration, so Export and Import leave it alone.
/// The file is read once when this is created; a missing or unreadable file, or one that is not valid JSON, gives the defaults.
/// A change is written <see cref="SaveDelay"/> after the last one, so dragging the slider writes the file once.
/// </summary>
internal sealed partial class UiPreferences : ObservableObject
{
    /// <summary>The narrowest gallery tile, in pixels.</summary>
    public const int MinTileWidth = 120;

    /// <summary>The widest gallery tile, in pixels; thumbnails are decoded at this width so they stay sharp.</summary>
    public const int MaxTileWidth = 600;

    /// <summary>The gallery tile width before the slider is first moved, in pixels.</summary>
    public const int DefaultTileWidth = 240;

    /// <summary>The file's name in the scraper's settings folder.</summary>
    public const string FileName = "ui-preferences.json";

    /// <summary>How long after the last change the file is written.</summary>
    public static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    private readonly string path;
    private readonly TimeProvider timeProvider;
    private readonly ILogger<UiPreferences> logger;
    private readonly bool loaded;
    private CancellationTokenSource? pendingSave;

    /// <summary>Reads the preferences from <paramref name="path"/>, or uses the defaults.</summary>
    /// <param name="path">The preferences file; its folder is created when it is first written.</param>
    /// <param name="timeProvider">Times the wait before a change is written.</param>
    /// <param name="logger">Reports a file that could not be read or written.</param>
    public UiPreferences(string path, TimeProvider timeProvider, ILogger<UiPreferences> logger)
    {
        this.path = path;
        this.timeProvider = timeProvider;
        this.logger = logger;
        TileWidth = Read().Match(document => Math.Clamp(document.TileWidth ?? DefaultTileWidth, MinTileWidth, MaxTileWidth), _ => DefaultTileWidth);
        loaded = true;
    }

    /// <summary>The gallery tile width in pixels, from <see cref="MinTileWidth"/> to <see cref="MaxTileWidth"/>.</summary>
    [ObservableProperty]
    public partial double TileWidth { get; set; }

    /// <summary>The write started by the latest change; completed when nothing is waiting to be written.</summary>
    internal Task Saving { get; private set; } = Task.CompletedTask;

    /// <summary>Writes the preferences now.</summary>
    /// <returns><see cref="Unit"/>; or a <see cref="ScraperError"/> when the file cannot be written.</returns>
    public Task<Result<Unit, ScraperError>> SaveAsync(CancellationToken cancellationToken)
        => Try.RunAsync(async token =>
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new Document(TileWidth), ConfigurationDocument.JsonOptions), token);

            return Unit.Instance;
        }, cancellationToken).ToResultAsync(exception => new ScraperError(exception.Message));

    partial void OnTileWidthChanged(double value)
    {
        if (!loaded) return;

        pendingSave?.Cancel();
        pendingSave?.Dispose();
        pendingSave = new CancellationTokenSource();
        Saving = SaveLaterAsync(pendingSave.Token);
    }

    private async Task SaveLaterAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(SaveDelay, timeProvider, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (await SaveAsync(cancellationToken) is Fail<Unit, ScraperError> failure) UiPreferencesLog.SaveFailed(logger, path, failure.Error.Reason);
    }

    private Result<Document, ScraperError> Read()
    {
        if (!File.Exists(path)) return new Ok<Document, ScraperError>(new Document(null));

        var read = Try.Run(() => JsonSerializer.Deserialize<Document>(File.ReadAllText(path), ConfigurationDocument.JsonOptions) ?? new Document(null))
            .ToResult(exception => new ScraperError(exception.Message));
        if (read is Fail<Document, ScraperError> failure) UiPreferencesLog.ReadFailed(logger, path, failure.Error.Reason);

        return read;
    }

    private sealed record Document(double? TileWidth);
}

/// <summary>The UI preferences' log messages.</summary>
internal static partial class UiPreferencesLog
{
    [LoggerMessage(EventId = 500, Level = LogLevel.Warning, Message = "UI preferences {Path} unreadable, defaults used: {Reason}")]
    public static partial void ReadFailed(ILogger logger, string path, string reason);

    [LoggerMessage(EventId = 501, Level = LogLevel.Warning, Message = "UI preferences {Path} not saved: {Reason}")]
    public static partial void SaveFailed(ILogger logger, string path, string reason);
}
