using System.Globalization;
using AStarDev.Desktop.Notifications;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Memories;

/// <summary>Whether the day's memories are notified, and from what time; kept in the photo index database under <c>MemoriesNotification:</c> keys.</summary>
/// <param name="Enabled">Whether a notification is shown once a day.</param>
/// <param name="Time">The local time of day from which it is shown.</param>
internal sealed record MemoriesNotificationSettings(bool Enabled, TimeOnly Time)
{
    /// <summary>On, from 09:00.</summary>
    public static MemoriesNotificationSettings Default { get; } = new(true, new TimeOnly(9, 0));
}

/// <summary>What <see cref="MemoriesNotifier.NotifyAsync"/> did.</summary>
internal enum MemoriesNotificationOutcome
{
    /// <summary>The notification is switched off.</summary>
    Off,

    /// <summary>The chosen time has not come yet today.</summary>
    NotYet,

    /// <summary>Today has already been notified, by this process or another.</summary>
    AlreadyNotified,

    /// <summary>Today's selection has no photo taken on this day, so nothing was shown.</summary>
    NothingToShow,

    /// <summary>The notification was shown and clicked: the caller opens the memories.</summary>
    Clicked,

    /// <summary>The notification was shown and closed, or not clicked within <see cref="MemoriesNotifier.ClickWindow"/>.</summary>
    NotClicked
}

/// <summary>
/// Notifies the day's memories once a day, with no UI, so the app's in-app check and a headless run from a systemd timer can both call <see cref="NotifyAsync"/>.
/// The text counts the on this day photos of the selection the memories view shows today (<see cref="MemoryPicker.TodayAsync"/> with <see cref="MemoriesViewModel.DefaultCount"/>, refresh 0),
/// such as "On this day: 23 photos from 2014, 2018 and 2021". Favourites and forgotten photos alone are not "on this day", so they show nothing.
/// The local date notified is claimed in one SQL statement before the notification is shown, so two processes never both notify the same day.
/// </summary>
/// <param name="database">The photo index, which holds the settings and the date last notified.</param>
/// <param name="picker">Picks the day's selection.</param>
/// <param name="desktop">Shows the notification.</param>
/// <param name="localisation">The texts.</param>
/// <param name="time">Today, and the time of day.</param>
/// <param name="logger">Logs notifications shown and failures.</param>
internal sealed class MemoriesNotifier(PhotoDatabase database, MemoryPicker picker, IDesktopNotifier desktop, LocalisationService localisation, TimeProvider time, ILogger<MemoriesNotifier> logger)
{
    /// <summary>How long a notification waits for a click before it counts as not clicked.</summary>
    public static readonly TimeSpan ClickWindow = TimeSpan.FromHours(12);

    private const string Prefix = "MemoriesNotification:";
    private const string EnabledKey = Prefix + "Enabled";
    private const string TimeKey = Prefix + "Time";
    private const string LastNotifiedKey = Prefix + "LastNotifiedDate";
    private const string TimeFormat = "HH:mm";
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>The notification's summary line, such as "On this day".</summary>
    /// <param name="localisation">The texts.</param>
    public static string Title(LocalisationService localisation) => localisation.Get(PhotoManagerText.MemoriesNotificationTitle);

    /// <summary>The notification's body, such as "23 photos from 2014, 2018 and 2021", from the on this day groups of <paramref name="groups"/>.</summary>
    /// <param name="groups">The day's selection.</param>
    /// <param name="localisation">The texts, which word the count and join the years.</param>
    /// <returns>The body; none when no group is on this day.</returns>
    public static Option<string> Body(IReadOnlyList<MemoryGroup> groups, LocalisationService localisation)
    {
        var onThisDay = groups.Where(group => group.Source == MemorySource.OnThisDay).ToList();
        var count = onThisDay.Sum(group => group.Photos.Count);
        if (count == 0) return Option.None<string>();

        var years = onThisDay.Select(group => group.Year).OfType<int>().Distinct().Order().Select(year => year.ToString(CultureInfo.InvariantCulture)).ToList();
        var joined = years.Count < 2 ? string.Concat(years) : localisation.Format(PhotoManagerText.MemoriesNotificationYears, ("years", string.Join(", ", years[..^1])), ("last", years[^1]));

        return Option.Some(localisation.Format(count == 1 ? PhotoManagerText.MemoriesNotificationPhoto : PhotoManagerText.MemoriesNotificationPhotos, ("count", count), ("years", joined)));
    }

    /// <summary>The settings in force: those saved, else <see cref="MemoriesNotificationSettings.Default"/>.</summary>
    /// <returns>The settings; or why the photo index could not be read.</returns>
    public async Task<Result<MemoriesNotificationSettings, string>> SettingsAsync(CancellationToken cancellationToken)
        => (await ReadAsync(cancellationToken)).Map(Settings);

    /// <summary>Saves the settings.</summary>
    /// <param name="settings">The new settings; the time is kept to the minute.</param>
    /// <returns>The settings saved; or why they could not be saved.</returns>
    public Task<Result<MemoriesNotificationSettings, string>> SaveSettingsAsync(MemoriesNotificationSettings settings, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var values = new[] { (EnabledKey, settings.Enabled ? bool.TrueString : bool.FalseString), (TimeKey, settings.Time.ToString(TimeFormat, CultureInfo.InvariantCulture)) };
            var keys = values.Select(value => value.Item1).ToList();
            var saved = await context.Settings.Where(setting => keys.Contains(setting.Key)).ToDictionaryAsync(setting => setting.Key, token);
            foreach (var (key, value) in values)
            {
                if (!saved.TryGetValue(key, out var setting)) setting = context.Settings.Add(new PhotoIndexSetting { Key = key }).Entity;
                setting.Value = value;
            }

            _ = await context.SaveChangesAsync(token);

            return settings;
        }, cancellationToken);

    /// <summary>
    /// Shows today's notification when it is switched on, the chosen time has come and today has not been notified, then waits up to <see cref="ClickWindow"/> for a click.
    /// The date is recorded even when there is nothing to show or the notification fails, so the day is checked once. On <see cref="MemoriesNotificationOutcome.Clicked"/>
    /// the caller opens the memories: the app shows its memories tab, a headless run starts the app with <see cref="Application.MemoriesLaunch"/>.
    /// </summary>
    /// <returns>What it did; or why the photo index could not be read or the notification could not be shown.</returns>
    public async Task<Result<MemoriesNotificationOutcome, string>> NotifyAsync(CancellationToken cancellationToken)
    {
        var read = await ReadAsync(cancellationToken);
        if (read is Fail<Dictionary<string, string>, string> unread) return Failed(unread.Error);

        var saved = ((Ok<Dictionary<string, string>, string>)read).Value;
        var settings = Settings(saved);
        var now = time.GetLocalNow();
        var today = now.ToString(DateFormat, CultureInfo.InvariantCulture);
        if (!settings.Enabled) return MemoriesNotificationOutcome.Off;
        if (TimeOnly.FromDateTime(now.DateTime) < settings.Time) return MemoriesNotificationOutcome.NotYet;
        if (saved.TryGetValue(LastNotifiedKey, out var last) && last == today) return MemoriesNotificationOutcome.AlreadyNotified;

        var picked = await picker.TodayAsync(MemoriesViewModel.DefaultCount, 0, cancellationToken);
        if (picked is Fail<IReadOnlyList<MemoryGroup>, string> notPicked) return Failed(notPicked.Error);

        var claimed = await ClaimAsync(today, cancellationToken);
        if (claimed is Fail<bool, string> notClaimed) return Failed(notClaimed.Error);
        if (claimed is Ok<bool, string> { Value: false }) return MemoriesNotificationOutcome.AlreadyNotified;

        var groups = ((Ok<IReadOnlyList<MemoryGroup>, string>)picked).Value;
        if (Body(groups, localisation) is not Option<string>.Some { Value: var body }) return MemoriesNotificationOutcome.NothingToShow;

        var notification = new DesktopNotification(
            localisation.Get(PhotoManagerText.WindowTitle), localisation.Get(PhotoManagerText.MemoriesNotificationAction), Title(localisation), body, NotificationUrgency.Normal);
        var shown = await desktop.ShowAsync(notification, ClickWindow, cancellationToken);
        if (shown is Fail<bool, string> notShown) return Failed(notShown.Error);

        var clicked = ((Ok<bool, string>)shown).Value;
        MemoriesNotifierLog.Shown(logger, groups.Where(group => group.Source == MemorySource.OnThisDay).Sum(group => group.Photos.Count), clicked);

        return clicked ? MemoriesNotificationOutcome.Clicked : MemoriesNotificationOutcome.NotClicked;
    }

    private static MemoriesNotificationSettings Settings(Dictionary<string, string> saved)
        => new(
            saved.TryGetValue(EnabledKey, out var enabled) ? enabled == bool.TrueString : MemoriesNotificationSettings.Default.Enabled,
            saved.TryGetValue(TimeKey, out var text) && TimeOnly.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : MemoriesNotificationSettings.Default.Time);

    private Result<MemoriesNotificationOutcome, string> Failed(string reason)
    {
        MemoriesNotifierLog.Failed(logger, reason);

        return reason;
    }

    // One statement, so of two processes checking at once only one changes the row and notifies.
    private Task<Result<bool, string>> ClaimAsync(string today, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) => await context.Database.ExecuteSqlAsync(
            $"INSERT INTO Settings (Key, Value) VALUES ({LastNotifiedKey}, {today}) ON CONFLICT (Key) DO UPDATE SET Value = excluded.Value WHERE Settings.Value <> excluded.Value", token) == 1, cancellationToken);

    private Task<Result<Dictionary<string, string>, string>> ReadAsync(CancellationToken cancellationToken)
        => database.ReadAsync((context, token) => context.Settings.AsNoTracking().Where(setting => setting.Key.StartsWith(Prefix)).ToDictionaryAsync(setting => setting.Key, setting => setting.Value, token), cancellationToken);
}
