using System.Globalization;
using System.Text.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Memories;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Photos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace AStarDev.PhotoManager.Wallpaper;

/// <summary>Whether the wallpaper rotates, and how often; kept in the photo index database under <c>Wallpaper:</c> keys.</summary>
/// <param name="Enabled">Whether the app changes the wallpaper every <paramref name="IntervalMinutes"/>.</param>
/// <param name="IntervalMinutes">Minutes between changes, 1 to 1,440.</param>
internal sealed record WallpaperSettings(bool Enabled, int IntervalMinutes)
{
    /// <summary>Off, every 30 minutes once switched on.</summary>
    public static WallpaperSettings Default { get; } = new(false, 30);
}

/// <summary>Why the wallpaper was not changed.</summary>
internal enum WallpaperProblem
{
    /// <summary>The desktop is neither GNOME nor Cinnamon; nothing was run.</summary>
    UnsupportedDesktop,

    /// <summary>No photo fits: none is landscape, at least the screen size and not shown lately.</summary>
    NoPhoto,

    /// <summary>The photo index, the copy or <c>gsettings</c> failed.</summary>
    Failed
}

/// <summary>Why the wallpaper was not changed.</summary>
/// <param name="Problem">What went wrong.</param>
/// <param name="Detail">The desktop for <see cref="WallpaperProblem.UnsupportedDesktop"/>, the screen size for <see cref="WallpaperProblem.NoPhoto"/>, else the reason.</param>
internal sealed record WallpaperError(WallpaperProblem Problem, string Detail);

/// <summary>
/// Sets the desktop wallpaper to a photo from the library, with no UI, so the app's timer and a headless run can both call <see cref="NextAsync"/>.
/// The photo comes from the memory picker, landscape, at least the largest screen the app last saw (1920 × 1080 until it has seen one) and outside the excluded folders.
/// An upright JPEG copy goes under <c>wallpaper/</c> beside the photo index, under a new name each time so the desktop notices the change, and only it and the previous copy are kept.
/// It is set through <c>gsettings</c> on GNOME or Cinnamon, as <c>XDG_CURRENT_DESKTOP</c> names them; on any other desktop nothing is run.
/// </summary>
/// <param name="database">The photo index, which holds the settings and the current wallpaper.</param>
/// <param name="picker">Picks the photo.</param>
/// <param name="runner">Runs <c>gsettings</c>.</param>
/// <param name="time">Names the copies.</param>
/// <param name="currentDesktop">The <c>XDG_CURRENT_DESKTOP</c> value.</param>
/// <param name="logger">Logs changes and failures, without file paths.</param>
internal sealed class WallpaperChanger(PhotoDatabase database, MemoryPicker picker, IProcessRunner runner, TimeProvider time, string? currentDesktop, ILogger<WallpaperChanger> logger)
{
    /// <summary>The screen size assumed until the app has seen one.</summary>
    public static readonly (int Width, int Height) DefaultScreen = (1920, 1080);

    private const string Prefix = "Wallpaper:";
    private const string EnabledKey = "Enabled";
    private const string IntervalKey = "IntervalMinutes";
    private const string ScreenWidthKey = "ScreenWidth";
    private const string ScreenHeightKey = "ScreenHeight";
    private const string CurrentKey = "CurrentItemId";
    private const string LastChangedKey = "LastChangedUtc";
    private const string ExcludedFoldersKey = "ExcludedFolders";

    // A timer fires on the minute, a little before the interval has passed since the last change was written at the end of the previous run.
    private static readonly TimeSpan Slack = TimeSpan.FromMinutes(1);

    /// <summary>The folder the wallpaper copies are written to: <c>wallpaper/</c> beside the photo index, so under <c>$XDG_DATA_HOME/astardev-photomanager/</c>.</summary>
    public string Folder { get; } = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(database.Path))!, "wallpaper");

    /// <summary>The settings in force: those saved, else <see cref="WallpaperSettings.Default"/>.</summary>
    /// <returns>The settings; or why the photo index could not be read.</returns>
    public async Task<Result<WallpaperSettings, string>> SettingsAsync(CancellationToken cancellationToken)
        => (await ReadAsync(cancellationToken)).Map(saved => new WallpaperSettings(
            saved.TryGetValue(EnabledKey, out var enabled) ? enabled == bool.TrueString : WallpaperSettings.Default.Enabled,
            Number(saved, IntervalKey, WallpaperSettings.Default.IntervalMinutes)));

    /// <summary>Saves the settings.</summary>
    /// <param name="settings">The new settings.</param>
    /// <returns>The settings saved; or why the interval is out of range or they could not be saved.</returns>
    public async Task<Result<WallpaperSettings, string>> SaveSettingsAsync(WallpaperSettings settings, CancellationToken cancellationToken)
        => settings.IntervalMinutes is < 1 or > 1_440
            ? "The interval must be 1 to 1,440 minutes."
            : (await WriteAsync([(EnabledKey, settings.Enabled ? bool.TrueString : bool.FalseString), (IntervalKey, Text(settings.IntervalMinutes))], cancellationToken)).Map(_ => settings);

    /// <summary>The folders whose photos, and those of the folders below them, are never set as wallpaper.</summary>
    /// <returns>The full folder paths, sorted; or why the photo index could not be read.</returns>
    public async Task<Result<IReadOnlyList<string>, string>> ExcludedFoldersAsync(CancellationToken cancellationToken)
        => (await ReadAsync(cancellationToken)).Map(ExcludedFolders);

    /// <summary>Saves the folders never used as wallpaper, without blanks, duplicates or trailing slashes, sorted.</summary>
    /// <param name="folders">Full folder paths.</param>
    /// <returns>The folders saved; or why they could not be saved.</returns>
    public async Task<Result<IReadOnlyList<string>, string>> SaveExcludedFoldersAsync(IEnumerable<string> folders, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> tidy = [.. folders.Where(folder => !string.IsNullOrWhiteSpace(folder)).Select(folder => Path.TrimEndingDirectorySeparator(folder.Trim())).Distinct().Order(StringComparer.Ordinal)];

        return (await WriteAsync([(ExcludedFoldersKey, JsonSerializer.Serialize(tidy))], cancellationToken)).Map(_ => tidy);
    }

    /// <summary>The folders that hold photos on this machine, to choose excluded folders from.</summary>
    /// <returns>Each full folder path and the photos directly in it; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyDictionary<string, int>, string>> PhotoFoldersAsync(CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var paths = await context.Photos.AsNoTracking().Where(photo => photo.LocalPath != null).Select(photo => photo.LocalPath!).Distinct().ToListAsync(token);

            return (IReadOnlyDictionary<string, int>)paths.GroupBy(path => Path.GetDirectoryName(path)!).ToDictionary(folder => folder.Key, folder => folder.Count());
        }, cancellationToken);

    /// <summary>Remembers the screen size photos must be at least, such as the largest screen the app sees, for later changes, headless ones included.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns><see cref="Unit"/>; or why the photo index could not be written.</returns>
    public Task<Result<Unit, string>> SaveScreenAsync(int width, int height, CancellationToken cancellationToken)
        => WriteAsync([(ScreenWidthKey, Text(width)), (ScreenHeightKey, Text(height))], cancellationToken);

    /// <summary>The photo last set as wallpaper.</summary>
    /// <returns>The photo, or none when none has been set or it has left the photo index; or why the photo index could not be read.</returns>
    public async Task<Result<Option<Photo>, string>> CurrentAsync(CancellationToken cancellationToken)
        => await (await ReadAsync(cancellationToken)).BindAsync(saved => saved.TryGetValue(CurrentKey, out var text) && Guid.TryParse(text, out var itemId)
            ? database.ReadAsync(async (context, token) => Option.FromNullable(await context.Photos.AsNoTracking().SingleOrDefaultAsync(photo => photo.ItemId == itemId, token)), cancellationToken)
            : Task.FromResult(Result.Success<Option<Photo>, string>(Option.None<Photo>())));

    /// <summary>
    /// Changes the wallpaper as <see cref="NextAsync"/> does, only when the rotation is on and its interval has passed since the last change, give or take a minute.
    /// The last change is kept in the photo index, so the app and a headless run from a systemd timer never change it twice in one interval.
    /// </summary>
    /// <returns>The photo set, or none when it was not due; or why the wallpaper was not changed.</returns>
    public async Task<Result<Option<Photo>, WallpaperError>> NextIfDueAsync(CancellationToken cancellationToken)
    {
        var read = await ReadAsync(cancellationToken);
        if (read is Fail<Dictionary<string, string>, string> unread) return new WallpaperError(WallpaperProblem.Failed, unread.Error);

        var saved = ((Ok<Dictionary<string, string>, string>)read).Value;
        var interval = TimeSpan.FromMinutes(Number(saved, IntervalKey, WallpaperSettings.Default.IntervalMinutes));
        var enabled = saved.TryGetValue(EnabledKey, out var text) ? text == bool.TrueString : WallpaperSettings.Default.Enabled;
        var recent = saved.TryGetValue(LastChangedKey, out var last) && DateTimeOffset.TryParse(last, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var changed)
            && time.GetUtcNow() - changed < interval - Slack;
        if (!enabled || recent) return Option.None<Photo>();

        return (await NextAsync(cancellationToken)).Map(Option.Some);
    }

    /// <summary>Picks a photo, copies it upright into <see cref="Folder"/> and sets it as the wallpaper; it then counts as shown, becomes <see cref="CurrentAsync"/> and starts the next interval.</summary>
    /// <returns>The photo set; or why the wallpaper was not changed.</returns>
    public async Task<Result<Photo, WallpaperError>> NextAsync(CancellationToken cancellationToken)
    {
        if (DesktopBackground.Detect(currentDesktop) is not Option<WallpaperDesktop>.Some { Value: var desktop }) return Failed(WallpaperProblem.UnsupportedDesktop, currentDesktop ?? string.Empty);
        var read = await ReadAsync(cancellationToken);
        if (read is Fail<Dictionary<string, string>, string> unread) return Failed(WallpaperProblem.Failed, unread.Error);

        var saved = ((Ok<Dictionary<string, string>, string>)read).Value;
        var (width, height) = (Number(saved, ScreenWidthKey, DefaultScreen.Width), Number(saved, ScreenHeightKey, DefaultScreen.Height));
        var picked = await picker.PickOneAsync([MemoryFilters.Landscape, MemoryFilters.AtLeast(width, height), MemoryFilters.OutsideFolders(ExcludedFolders(saved))], cancellationToken);
        if (picked is Fail<Option<MemoryPick>, string> notPicked) return Failed(WallpaperProblem.Failed, notPicked.Error);
        if (((Ok<Option<MemoryPick>, string>)picked).Value is not Option<MemoryPick>.Some { Value.Photo: var photo }) return Failed(WallpaperProblem.NoPhoto, $"{width} × {height}");

        var copy = Path.Combine(Folder, $"{time.GetUtcNow().ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture)}-{photo.ItemId:N}.jpg");
        var written = await Task.Run(() => WriteCopy(photo, copy, width, height), cancellationToken);
        var set = await written.BindAsync(_ => SetAsync(desktop, copy, cancellationToken));
        if (set is Fail<Unit, string> notSet)
        {
            _ = Try.Run(() => DeleteFile(copy));
            WallpaperLog.Failed(logger, notSet.Error);

            return Failed(WallpaperProblem.Failed, notSet.Error);
        }

        Tidy(copy);
        // A failure here only lets the photo come round again sooner, or loses the "show me this photo" link; the wallpaper itself is set.
        _ = await picker.MarkShownAsync([photo.ItemId], cancellationToken);
        _ = await WriteAsync([(CurrentKey, photo.ItemId.ToString()), (LastChangedKey, time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture))], cancellationToken);
        WallpaperLog.Changed(logger, desktop);

        return photo;
    }

    private static Result<Photo, WallpaperError> Failed(WallpaperProblem problem, string detail) => new WallpaperError(problem, detail);

    // Big enough to fill the screen when the desktop zooms the picture to cover it: the screen's width, or more for a photo wider than the screen's shape.
    private static Result<Unit, string> WriteCopy(Photo photo, string copy, int screenWidth, int screenHeight)
    {
        var (width, height) = photo.Orientation is >= 5 and <= 8 ? (photo.Height!.Value, photo.Width!.Value) : (photo.Width!.Value, photo.Height!.Value);
        var edge = Math.Max(screenWidth, (int)Math.Ceiling((double)screenHeight * width / height));
        if (PhotoRenderer.Upright(photo.LocalPath!, photo.Orientation, edge) is not Option<SKImage>.Some { Value: var upright }) return "The photo could not be decoded.";

        using var image = upright;

        return Try.Run(() =>
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
            using var file = File.Create(copy);
            data.SaveTo(file);

            return Unit.Instance;
        }).ToResult(exception => exception.Message);
    }

    private async Task<Result<Unit, string>> SetAsync(WallpaperDesktop desktop, string path, CancellationToken cancellationToken)
    {
        foreach (var command in DesktopBackground.Commands(desktop, path))
        {
            if (await runner.RunAsync(command.Program, command.Arguments, cancellationToken) is Fail<Unit, string> failed) return failed;
        }

        return Unit.Instance;
    }

    // Keeps the new copy and the one before it, which the desktop may still be fading from. Names start with the time, so they sort oldest first.
    private void Tidy(string current)
    {
        foreach (var old in Directory.EnumerateFiles(Folder, "*.jpg").Where(file => file != current).OrderDescending(StringComparer.Ordinal).Skip(1))
        {
            _ = Try.Run(() => DeleteFile(old));
        }
    }

    private static Unit DeleteFile(string path)
    {
        File.Delete(path);

        return Unit.Instance;
    }

    private Task<Result<Dictionary<string, string>, string>> ReadAsync(CancellationToken cancellationToken)
        => database.ReadAsync((context, token) => context.Settings.AsNoTracking().Where(setting => setting.Key.StartsWith(Prefix)).ToDictionaryAsync(setting => setting.Key[Prefix.Length..], setting => setting.Value, token), cancellationToken);

    private Task<Result<Unit, string>> WriteAsync(IReadOnlyList<(string Key, string Value)> values, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var keys = values.Select(value => Prefix + value.Key).ToList();
            var saved = await context.Settings.Where(setting => keys.Contains(setting.Key)).ToDictionaryAsync(setting => setting.Key, token);
            foreach (var (key, value) in values)
            {
                if (!saved.TryGetValue(Prefix + key, out var setting)) setting = context.Settings.Add(new PhotoIndexSetting { Key = Prefix + key }).Entity;
                setting.Value = value;
            }

            _ = await context.SaveChangesAsync(token);

            return Unit.Instance;
        }, cancellationToken);

    private static int Number(Dictionary<string, string> saved, string key, int fallback) => saved.TryGetValue(key, out var text) && int.TryParse(text, CultureInfo.InvariantCulture, out var number) ? number : fallback;

    private static IReadOnlyList<string> ExcludedFolders(Dictionary<string, string> saved)
        => saved.TryGetValue(ExcludedFoldersKey, out var json) ? JsonSerializer.Deserialize<List<string>>(json) ?? [] : [];

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
