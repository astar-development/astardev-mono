using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.PhotoAndFileManager.Photos;

/// <summary>One photo in the grid, with its thumbnail while it is in view.</summary>
/// <param name="photo">The photo's row in the photo index.</param>
/// <param name="mark">What the user said about the photo; <see langword="null"/> when nothing.</param>
internal sealed partial class PhotoTile(Photo photo, PhotoMark? mark = null) : ObservableObject
{
    private CancellationTokenSource? loading;

    /// <summary>The photo's row in the photo index.</summary>
    public Photo Photo { get; } = photo;

    /// <summary>CloudSync's item id.</summary>
    public Guid ItemId => Photo.ItemId;

    /// <summary>The file name, for tooltips and screen readers.</summary>
    public string Name => Path.GetFileName(Photo.RelativePath);

    /// <summary>What to show in place of a thumbnail for a file that is neither a photo nor a video, such as <c>PDF</c>; <see langword="null"/> for photos and videos.</summary>
    public string? OtherType { get; init; }

    /// <summary>Whether this is a photo or a video.</summary>
    public bool IsPhoto => OtherType is null;

    /// <summary>The lines shown under the tile by a screen that describes its files; empty otherwise.</summary>
    public string Caption { get; init; } = string.Empty;

    /// <summary>The thumbnail; <see langword="null"/> while it loads, out of view or when there is none.</summary>
    [ObservableProperty]
    public partial IImage? Thumbnail { get; private set; }

    /// <summary>Whether the photo has no thumbnail, so a placeholder shows instead.</summary>
    [ObservableProperty]
    public partial bool NoPreview { get; private set; }

    /// <summary>Whether the user starred the photo.</summary>
    [ObservableProperty]
    public partial bool IsFavourite { get; set; } = mark?.Favourite ?? false;

    /// <summary>Whether the photo must never be shown as wallpaper or in memories.</summary>
    [ObservableProperty]
    public partial bool IsNeverShown { get; set; } = mark?.NeverShow ?? false;

    /// <summary>Whether the photo is one of several the user picked to act on together, such as setting their date.</summary>
    [ObservableProperty]
    public partial bool IsPicked { get; set; }

    /// <summary>Whether this is the photo the user picked.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Cancels any load under way and starts a new one.</summary>
    /// <returns>The new load's token, cancelled by <see cref="Release"/>.</returns>
    public CancellationToken BeginLoad()
    {
        Release();
        loading = new CancellationTokenSource();

        return loading.Token;
    }

    /// <summary>Loads the thumbnail through <paramref name="thumbnails"/> and shows it, unless <see cref="Release"/> is called first, as when the tile scrolls out of view.</summary>
    /// <param name="thumbnails">Makes and keeps the thumbnails.</param>
    /// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public async Task ShowThumbnailAsync(ThumbnailCache thumbnails, Func<Stream, IImage> images, Action<Action> post)
    {
        if (!IsPhoto) return;

        var token = BeginLoad();
        try
        {
            var thumbnail = Photo.LocalPath is { } localPath
                ? (await thumbnails.GetAsync(ItemId, Version(Photo), localPath, Photo.Orientation, token)).Bind(path => LoadImage(path, images))
                : Option.None<IImage>();
            post(() =>
            {
                if (!token.IsCancellationRequested) Show(thumbnail.ToNullable());
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The tile scrolled out of view.
        }
    }

    /// <summary>Shows a loaded thumbnail, or the placeholder when <paramref name="thumbnail"/> is <see langword="null"/>.</summary>
    public void Show(IImage? thumbnail) => (Thumbnail, NoPreview) = (thumbnail, thumbnail is null);

    /// <summary>Cancels any load under way and lets go of the thumbnail, once the tile scrolls out of view.</summary>
    public void Release()
    {
        loading?.Cancel();
        loading?.Dispose();
        loading = null;
        (Thumbnail, NoPreview) = (null, false);
    }

    // The local hash names the thumbnail; a photo not hashed yet falls back to its modified time.
    private static string Version(Photo photo) => photo.LocalHash ?? photo.ModifiedUtc.UtcTicks.ToString(CultureInfo.InvariantCulture);

    private static Option<IImage> LoadImage(string path, Func<Stream, IImage> images) => Try.Run(() =>
    {
        using var stream = File.OpenRead(path);

        return images(stream);
    }).Match(image => Option.Some(image), _ => Option.None<IImage>());
}

/// <summary>One line of the viewer's details panel.</summary>
/// <param name="Label">What the value is, such as "Camera".</param>
/// <param name="Value">The value, or "Unknown".</param>
internal sealed record PhotoDetail(string Label, string Value);
