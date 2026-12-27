using System.Globalization;
using System.Text.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Memories;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace AStarDev.PhotoAndFileManager.Wallpaper;

/// <summary>Whether the wallpaper rotates, and how often; kept in the photo index database under <c>Wallpaper:</c> keys.</summary>
/// <param name="Enabled">Whether the app changes the wallpaper every <paramref name="IntervalMinutes"/>.</param>
/// <param name="IntervalMinutes">Minutes between changes, 1 to 1,440.</param>
/// <param name="RepeatDays">Days before a photo set as wallpaper may be set again, 0 to 365; after a restart too.</param>
internal sealed record WallpaperSettings(bool Enabled, int IntervalMinutes, int RepeatDays)
{
    /// <summary>Off, every 30 minutes once switched on, no photo again within 7 days.</summary>
    public static WallpaperSettings Default { get; } = new(false, 30, 7);
}

/// <summary>Why the wallpaper was not changed.</summary>
internal enum WallpaperProblem
{
    /// <summary>The desktop is not one the photo and file manager can set; nothing was run.</summary>
    UnsupportedDesktop,

    /// <summary>No photo fits any screen: none is landscape, at least the screen's size and not set as wallpaper within the repeat window.</summary>
    NoPhoto,

    /// <summary>The photo index, the copy, or the command that sets the wallpaper failed.</summary>
    Failed
}

/// <summary>Why the wallpaper was not changed.</summary>
/// <param name="Problem">What went wrong.</param>
/// <param name="Detail">The desktop for <see cref="WallpaperProblem.UnsupportedDesktop"/>, the screen sizes for <see cref="WallpaperProblem.NoPhoto"/>, else the reason.</param>
internal sealed record WallpaperError(WallpaperProblem Problem, string Detail);

/// <summary>
/// Sets the desktop wallpaper to photos from the library, with no UI, so the app's timer and a headless run can both call <see cref="NextAsync"/>.
/// On KDE Plasma each screen gets its own photo, picked for that screen's size; Plasma is asked for its screens on every change.
/// Elsewhere one photo covers every screen, at least the largest screen the app last saw (1920 × 1080 until it has seen one).
/// Photos come from the memory picker, landscape, outside the excluded folders and not set as wallpaper within the repeat window; the memories' own repeat window does not apply.
/// An upright JPEG copy per screen goes under <c>wallpaper/</c> beside the photo index, under a new name each time so the desktop notices the change; only this change's copies and the previous change's are kept.
/// On a desktop <see cref="DesktopBackground.Detect"/> does not know, nothing is run.
/// </summary>
/// <param name="database">The photo index, which holds the settings and the current wallpaper.</param>
/// <param name="picker">Picks the photos.</param>
/// <param name="runner">Runs the commands that read the screens and set the wallpaper.</param>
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
    private const string RepeatDaysKey = "RepeatDays";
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
            Number(saved, IntervalKey, WallpaperSettings.Default.IntervalMinutes),
            Number(saved, RepeatDaysKey, WallpaperSettings.Default.RepeatDays)));

    /// <summary>Saves the settings.</summary>
    /// <param name="settings">The new settings.</param>
    /// <returns>The settings saved; or why the interval or repeat window is out of range or they could not be saved.</returns>
    public async Task<Result<WallpaperSettings, string>> SaveSettingsAsync(WallpaperSettings settings, CancellationToken cancellationToken)
        => settings.IntervalMinutes is < 1 or > 1_440 ? "The interval must be 1 to 1,440 minutes."
            : settings.RepeatDays is < 0 or > 365 ? "The repeat window must be 0 to 365 days."
            : (await WriteAsync(
                [(EnabledKey, settings.Enabled ? bool.TrueString : bool.FalseString), (IntervalKey, Text(settings.IntervalMinutes)), (RepeatDaysKey, Text(settings.RepeatDays))],
                cancellationToken)).Map(_ => settings);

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

    /// <summary>The photos last set as wallpaper, one per screen.</summary>
    /// <returns>The photos in screen order, without those that have left the photo index; empty when none has been set; or why the photo index could not be read.</returns>
    public async Task<Result<IReadOnlyList<Photo>, string>> CurrentAsync(CancellationToken cancellationToken)
        => await (await ReadAsync(cancellationToken)).BindAsync(saved =>
        {
            List<Guid> itemIds = [.. (saved.GetValueOrDefault(CurrentKey) ?? string.Empty).Split(',').Select(text => Guid.TryParse(text, out var itemId) ? itemId : Guid.Empty).Where(itemId => itemId != Guid.Empty)];

            return database.ReadAsync<IReadOnlyList<Photo>>(async (context, token) =>
            {
                var photos = await context.Photos.AsNoTracking().Where(photo => itemIds.Contains(photo.ItemId)).ToDictionaryAsync(photo => photo.ItemId, token);

                return [.. itemIds.Where(photos.ContainsKey).Select(itemId => photos[itemId])];
            }, cancellationToken);
        });

    /// <summary>
    /// Changes the wallpaper as <see cref="NextAsync"/> does, only when the rotation is on and its interval has passed since the last change, give or take a minute.
    /// The last change is kept in the photo index, so the app and a headless run from a systemd timer never change it twice in one interval.
    /// </summary>
    /// <returns>The photos set, or none when it was not due; or why the wallpaper was not changed.</returns>
    public async Task<Result<Option<IReadOnlyList<Photo>>, WallpaperError>> NextIfDueAsync(CancellationToken cancellationToken)
    {
        var read = await ReadAsync(cancellationToken);
        if (read is Fail<Dictionary<string, string>, string> unread) return new WallpaperError(WallpaperProblem.Failed, unread.Error);

        var saved = ((Ok<Dictionary<string, string>, string>)read).Value;
        var interval = TimeSpan.FromMinutes(Number(saved, IntervalKey, WallpaperSettings.Default.IntervalMinutes));
        var enabled = saved.TryGetValue(EnabledKey, out var text) ? text == bool.TrueString : WallpaperSettings.Default.Enabled;
        var recent = saved.TryGetValue(LastChangedKey, out var last) && DateTimeOffset.TryParse(last, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var changed)
            && time.GetUtcNow() - changed < interval - Slack;
        if (!enabled || recent) return Option.None<IReadOnlyList<Photo>>();

        return (await NextAsync(cancellationToken)).Map(Option.Some);
    }

    /// <summary>
    /// Picks a photo for each screen, never the same one twice, copies each upright into <see cref="Folder"/> and sets them as the wallpaper.
    /// They then count as set for the repeat window, become <see cref="CurrentAsync"/> and start the next interval. A screen no photo fits keeps its wallpaper.
    /// </summary>
    /// <returns>The photos set, in screen order; or why the wallpaper was not changed.</returns>
    public async Task<Result<IReadOnlyList<Photo>, WallpaperError>> NextAsync(CancellationToken cancellationToken)
    {
        if (DesktopBackground.Detect(currentDesktop) is not Option<WallpaperDesktop>.Some { Value: var desktop }) return Failed(WallpaperProblem.UnsupportedDesktop, currentDesktop ?? string.Empty);
        var read = await ReadAsync(cancellationToken);
        if (read is Fail<Dictionary<string, string>, string> unread) return Failed(WallpaperProblem.Failed, unread.Error);

        var saved = ((Ok<Dictionary<string, string>, string>)read).Value;
        var screens = await ScreensAsync(desktop, saved, cancellationToken);
        if (screens is Fail<IReadOnlyList<WallpaperScreen>, string> unknown) return Failed(WallpaperProblem.Failed, unknown.Error);

        var stamp = time.GetUtcNow().ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        var repeatFrom = time.GetUtcNow().AddDays(-Number(saved, RepeatDaysKey, WallpaperSettings.Default.RepeatDays));
        var picks = new List<(WallpaperScreen Screen, Photo Photo, string Copy)>();
        var missing = new List<WallpaperScreen>();

        // The largest screen picks first: the fewest photos fit it.
        foreach (var screen in ((Ok<IReadOnlyList<WallpaperScreen>, string>)screens).Value.OrderByDescending(screen => (long)screen.Width * screen.Height))
        {
            List<Guid> taken = [.. picks.Select(pick => pick.Photo.ItemId)];
            var picked = await picker.PickOneAsync(
                [
                    MemoryFilters.Landscape, MemoryFilters.AtLeast(screen.Width, screen.Height), MemoryFilters.OutsideFolders(ExcludedFolders(saved)),
                    photo => photo.LastWallpaperUtc == null || photo.LastWallpaperUtc < repeatFrom, photo => !taken.Contains(photo.ItemId)
                ], false, cancellationToken);
            if (picked is Fail<Option<MemoryPick>, string> notPicked) return Failed(WallpaperProblem.Failed, notPicked.Error);

            if (((Ok<Option<MemoryPick>, string>)picked).Value is Option<MemoryPick>.Some { Value.Photo: var photo })
                picks.Add((screen, photo, Path.Combine(Folder, $"{stamp}-{Text(screen.Screen)}-{photo.ItemId:N}.jpg")));
            else
                missing.Add(screen);
        }

        if (picks.Count == 0) return Failed(WallpaperProblem.NoPhoto, string.Join(", ", missing.OrderBy(screen => screen.Screen).Select(screen => $"{screen.Width} × {screen.Height}")));

        picks = [.. picks.OrderBy(pick => pick.Screen.Screen)];
        var set = await Task.Run(() => picks.Aggregate(Result.Success<Unit, string>(Unit.Instance), (done, pick) => done.Bind(_ => WriteCopy(pick.Photo, pick.Copy, pick.Screen.Width, pick.Screen.Height))), cancellationToken);
        set = await set.BindAsync(_ => SetAsync(desktop, [.. picks.Select(pick => new ScreenWallpaper(pick.Screen.Screen, pick.Copy))], cancellationToken));
        if (set is Fail<Unit, string> notSet)
        {
            foreach (var pick in picks) _ = Try.Run(() => DeleteFile(pick.Copy));
            WallpaperLog.Failed(logger, notSet.Error);

            return Failed(WallpaperProblem.Failed, notSet.Error);
        }

        Tidy(stamp, [.. missing.Select(screen => screen.Screen)]);
        foreach (var screen in missing) WallpaperLog.NoPhotoForScreen(logger, screen.Width, screen.Height);
        List<Guid> itemIds = [.. picks.Select(pick => pick.Photo.ItemId)];
        var now = time.GetUtcNow();

        // A failure here only lets the photos come round again sooner, or loses the "show me this photo" link; the wallpaper itself is set.
        _ = await database.ReadAsync(async (context, token) => await context.Photos.Where(photo => itemIds.Contains(photo.ItemId)).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.LastWallpaperUtc, now), token), cancellationToken);
        _ = await WriteAsync([(CurrentKey, string.Join(',', itemIds)), (LastChangedKey, now.ToString("O", CultureInfo.InvariantCulture))], cancellationToken);
        WallpaperLog.Changed(logger, desktop);

        return picks.Select(pick => pick.Photo).ToList();
    }

    // Plasma is asked each time, so a screen plugged in or out is seen by headless runs too.
    // shortcut: Plasma gives sizes in logical pixels, so a scaled screen takes photos and copies below its physical size; ask KScreen for the scale if that shows.
    private async Task<Result<IReadOnlyList<WallpaperScreen>, string>> ScreensAsync(WallpaperDesktop desktop, Dictionary<string, string> saved, CancellationToken cancellationToken)
        => desktop == WallpaperDesktop.Plasma
            ? (await runner.ReadAsync(DesktopBackground.PlasmaScreens.Program, DesktopBackground.PlasmaScreens.Arguments, cancellationToken)).Bind(DesktopBackground.ParseScreens)
                .Bind(found => found.Count > 0 ? Result.Success<IReadOnlyList<WallpaperScreen>, string>(found) : Result.Failure<IReadOnlyList<WallpaperScreen>, string>("Plasma reported no screens."))
            : Result.Success<IReadOnlyList<WallpaperScreen>, string>([new WallpaperScreen(0, Number(saved, ScreenWidthKey, DefaultScreen.Width), Number(saved, ScreenHeightKey, DefaultScreen.Height))]);

    private static Result<IReadOnlyList<Photo>, WallpaperError> Failed(WallpaperProblem problem, string detail) => new WallpaperError(problem, detail);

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

    private async Task<Result<Unit, string>> SetAsync(WallpaperDesktop desktop, IReadOnlyList<ScreenWallpaper> copies, CancellationToken cancellationToken)
    {
        foreach (var command in DesktopBackground.Commands(desktop, copies))
        {
            if (await runner.RunAsync(command.Program, command.Arguments, cancellationToken) is Fail<Unit, string> failed) return failed;
        }

        return Unit.Instance;
    }

    // Keeps this change's copies and the change's before, which the desktop may still be fading from, and the newest copy of each screen this change skipped, which it still shows.
    // Names are <time>-<screen>-<item id>.jpg, so they sort oldest first.
    private void Tidy(string stamp, IReadOnlyCollection<int> skipped)
    {
        var files = Directory.EnumerateFiles(Folder, "*.jpg").Select(file => Path.GetFileName(file).Split('-') is var parts ? (File: file, Stamp: parts[0], Screen: parts.Length == 3 ? parts[1] : null) : default).ToList();
        var kept = files.Select(file => file.Stamp).Where(other => string.CompareOrdinal(other, stamp) < 0).Distinct().OrderDescending(StringComparer.Ordinal).Take(1).Append(stamp).ToHashSet();
        kept.UnionWith(skipped.Select(Text).Select(screen => files.Where(file => file.Screen == screen).Select(file => file.Stamp).Max(StringComparer.Ordinal)).OfType<string>());

        foreach (var (old, _, _) in files.Where(file => !kept.Contains(file.Stamp)))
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
