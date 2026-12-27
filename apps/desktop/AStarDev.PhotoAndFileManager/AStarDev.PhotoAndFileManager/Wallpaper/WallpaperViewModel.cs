using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.Schedule;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Wallpaper;

/// <summary>
/// The wallpaper settings: switched on or off, the interval, the days before a photo may come round again, the folders never used, ticked in a tree of the folders that hold photos, a button to change it now, the current wallpaper's photos, one per screen, which open in the shared viewer,
/// and the <see cref="Schedule"/> that changes it while the app is closed. While the app is open and the rotation is on, <see cref="RunAsync"/> changes the wallpaper
/// once the interval has passed since the last change, its own or a headless run's.
/// </summary>
/// <param name="changer">Changes the wallpaper and keeps its settings.</param>
/// <param name="installer">Installs the systemd user timer.</param>
/// <param name="time">Measures the interval.</param>
/// <param name="marks">Stores the favourites and the photos never to be shown.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="folders">Opens the folder that holds a photo.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats dates, numbers and sizes.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
internal sealed partial class WallpaperViewModel(
    WallpaperChanger changer,
    ScheduleInstaller installer,
    TimeProvider time,
    PhotoMarkStore marks,
    ThumbnailCache thumbnails,
    IFolderOpener folders,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post) : PhotoListViewModel(marks, thumbnails, folders, localisation, culture, images, post)
{
    /// <summary>How often <see cref="RunAsync"/> checks whether the interval has passed.</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

    private DateTimeOffset lastChanged = time.GetUtcNow();
    private bool loaded;
    private bool showingExcluded;

    /// <summary>The systemd user timer that changes the wallpaper while the app is closed, rewritten when the interval changes.</summary>
    public ScheduleViewModel Schedule => field ??= new ScheduleViewModel(installer, ScheduledJob.Wallpaper, () => ScheduleUnits.WallpaperTimer(Minutes()), Localisation);

    /// <summary>Whether the wallpaper changes every <see cref="IntervalMinutes"/>; saved as it changes.</summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; set; } = WallpaperSettings.Default.Enabled;

    /// <summary>Minutes between changes, 1 to 1,440; saved as it changes. Decimal for the number box.</summary>
    [ObservableProperty]
    public partial decimal? IntervalMinutes { get; set; } = WallpaperSettings.Default.IntervalMinutes;

    /// <summary>Days before a photo set as wallpaper may be set again, 0 to 365; saved as it changes. Decimal for the number box.</summary>
    [ObservableProperty]
    public partial decimal? RepeatDays { get; set; } = WallpaperSettings.Default.RepeatDays;

    /// <summary>The folders whose photos, and those of the folders below them, are never set as wallpaper; saved as they change.</summary>
    public ObservableCollection<string> ExcludedFolders { get; } = [];

    /// <summary>The top of the tree of folders that hold photos, to tick the excluded ones in; empty when the photo index has none.</summary>
    public ObservableCollection<FolderNode> Folders { get; } = [];

    /// <summary>The photos last set as wallpaper, one per screen, in screen order; empty when none has been set.</summary>
    public ObservableCollection<PhotoTile> CurrentPhotos { get; } = [];

    /// <summary>The first of <see cref="CurrentPhotos"/>; <see langword="null"/> when none has been set.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowPhotoCommand))]
    public partial PhotoTile? CurrentPhoto { get; private set; }

    /// <summary>The settings being saved, one after another; done once the last change is saved.</summary>
    public Task Saving { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    protected override IList<PhotoTile> ViewerPhotos => CurrentPhotos;

    /// <summary>Loads the settings, then changes the wallpaper each time the interval has passed while the rotation is on, until <paramref name="cancellationToken"/> is cancelled.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await LoadAsync(cancellationToken);
            using var timer = new PeriodicTimer(Tick, time);
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (IsEnabled && time.GetUtcNow() - lastChanged >= Interval()) await ChangeIfDueAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    /// <summary>Remembers the largest of <paramref name="screens"/>, in pixels, as the size wallpaper photos must be at least.</summary>
    /// <param name="screens">The sizes of the screens the app sees.</param>
    public async Task RememberScreenAsync(IEnumerable<PixelSize> screens, CancellationToken cancellationToken)
    {
        if (screens.MaxBy(screen => (long)screen.Width * screen.Height) is { Width: > 0, Height: > 0 } largest) _ = await changer.SaveScreenAsync(largest.Width, largest.Height, cancellationToken);
    }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var settings = await changer.SettingsAsync(cancellationToken);
        var shown = await changer.CurrentAsync(cancellationToken);
        var excluded = await changer.ExcludedFoldersAsync(cancellationToken);
        var photoFolders = await changer.PhotoFoldersAsync(cancellationToken);
        _ = settings.Tap(saved => (IsEnabled, IntervalMinutes, RepeatDays) = (saved.Enabled, saved.IntervalMinutes, saved.RepeatDays), Failed);
        _ = photoFolders.Tap(ShowFolders, Failed);
        _ = excluded.Tap(ShowExcluded, Failed);
        _ = await shown.TapAsync(photos => ShowAsync(photos, cancellationToken));
        _ = shown.TapError(Failed);
        loaded = true;
    }

    [RelayCommand]
    private async Task ChangeNowAsync(CancellationToken cancellationToken)
    {
        var changed = await changer.NextAsync(cancellationToken);

        // A failure waits for the next interval too, rather than being retried every tick.
        lastChanged = time.GetUtcNow();
        if (changed is Ok<IReadOnlyList<Photo>, WallpaperError> ok) await ShowAsync(ok.Value, cancellationToken);
        MessageText = changed.Match(_ => string.Empty, Describe);
    }

    // The timer's change: skipped when a headless run changed the wallpaper within the interval.
    private async Task ChangeIfDueAsync(CancellationToken cancellationToken)
    {
        var changed = await changer.NextIfDueAsync(cancellationToken);

        lastChanged = time.GetUtcNow();
        if (changed is Ok<Option<IReadOnlyList<Photo>>, WallpaperError> { Value: Option<IReadOnlyList<Photo>>.Some { Value: var photos } }) await ShowAsync(photos, cancellationToken);
        MessageText = changed.Match(_ => string.Empty, Describe);
    }

    [RelayCommand]
    private Task RemoveExcludedFolderAsync(string folder, CancellationToken cancellationToken) => SaveExcludedAsync([.. ExcludedFolders.Where(kept => kept != folder)], cancellationToken);

    private async Task SaveExcludedAsync(IReadOnlyList<string> folders, CancellationToken cancellationToken)
        => _ = (await changer.SaveExcludedFoldersAsync(folders, cancellationToken)).Tap(ShowExcluded, Failed);

    private void ShowExcluded(IReadOnlyList<string> folders)
    {
        ExcludedFolders.Clear();
        foreach (var folder in folders) ExcludedFolders.Add(folder);
        showingExcluded = true;
        try
        {
            foreach (var node in Folders.SelectMany(top => top.SelfAndBelow())) node.IsExcluded = folders.Contains(node.Folder);
        }
        finally
        {
            showingExcluded = false;
        }
    }

    private void ShowFolders(IReadOnlyDictionary<string, int> photosPerFolder)
    {
        Folders.Clear();
        if (FolderTree.Build(photosPerFolder) is not { } top) return;

        foreach (var node in top.SelfAndBelow()) node.PropertyChanged += OnFolderTicked;
        Folders.Add(top);
    }

    private void OnFolderTicked(object? sender, PropertyChangedEventArgs e)
    {
        if (showingExcluded || e.PropertyName != nameof(FolderNode.IsExcluded) || sender is not FolderNode node) return;

        Saving = SaveTickAsync(Saving, node.Folder, node.IsExcluded);
    }

    // Waits for the save before, so quick ticks each build on the list the last one saved.
    private async Task SaveTickAsync(Task previous, string folder, bool excluded)
    {
        await previous;
        await SaveExcludedAsync(excluded ? [.. ExcludedFolders, folder] : [.. ExcludedFolders.Where(kept => kept != folder)], CancellationToken.None);
    }

    private bool CanShowPhoto() => CurrentPhoto is not null;

    [RelayCommand(CanExecute = nameof(CanShowPhoto))]
    private void ShowPhoto() => OpenCommand.Execute(CurrentPhoto);

    partial void OnIsEnabledChanged(bool value)
    {
        if (value) lastChanged = time.GetUtcNow();
        Save();
    }

    partial void OnIntervalMinutesChanged(decimal? value) => Save();

    partial void OnRepeatDaysChanged(decimal? value) => Save();

    private TimeSpan Interval() => TimeSpan.FromMinutes(Minutes());

    private int Minutes() => (int)(IntervalMinutes ?? WallpaperSettings.Default.IntervalMinutes);

    private void Save()
    {
        if (!loaded) return;

        var (previous, settings) = (Saving, new WallpaperSettings(IsEnabled, Minutes(), (int)(RepeatDays ?? WallpaperSettings.Default.RepeatDays)));
        Saving = SaveAsync(previous, settings);
    }

    private async Task SaveAsync(Task previous, WallpaperSettings settings)
    {
        await previous;
        _ = (await changer.SaveSettingsAsync(settings, CancellationToken.None)).TapError(Failed);
        await Schedule.UpdateAsync(CancellationToken.None);
    }

    private async Task ShowAsync(IReadOnlyList<Photo> photos, CancellationToken cancellationToken)
    {
        Close();
        foreach (var tile in CurrentPhotos) tile.Release();
        CurrentPhotos.Clear();
        var favourites = await Marks.FavouritesAsync(cancellationToken);
        foreach (var photo in photos)
        {
            var tile = new PhotoTile(photo) { IsFavourite = favourites is Ok<IReadOnlySet<Guid>, string> { Value: var starred } && starred.Contains(photo.ItemId) };
            CurrentPhotos.Add(tile);
            _ = ShowThumbnailAsync(tile);
        }

        CurrentPhoto = CurrentPhotos.FirstOrDefault();
    }

    private void Failed(string reason) => MessageText = Localisation.Format(PhotoManagerText.WallpaperFailed, ("reason", reason));

    private string Describe(WallpaperError error) => error.Problem switch
    {
        WallpaperProblem.UnsupportedDesktop => Localisation.Format(PhotoManagerText.WallpaperUnsupportedDesktop, ("desktop", error.Detail)),
        WallpaperProblem.NoPhoto => Localisation.Format(PhotoManagerText.WallpaperNoPhoto, ("size", error.Detail)),
        _ => Localisation.Format(PhotoManagerText.WallpaperFailed, ("reason", error.Detail))
    };
}
