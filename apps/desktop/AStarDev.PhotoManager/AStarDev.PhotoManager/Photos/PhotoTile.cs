using AStarDev.PhotoManager.PhotoIndex;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.PhotoManager.Photos;

/// <summary>One photo in the grid, with its thumbnail while it is in view.</summary>
/// <param name="photo">The photo's row in the photo index.</param>
internal sealed partial class PhotoTile(Photo photo) : ObservableObject
{
    private CancellationTokenSource? loading;

    /// <summary>The photo's row in the photo index.</summary>
    public Photo Photo { get; } = photo;

    /// <summary>CloudSync's item id.</summary>
    public Guid ItemId => Photo.ItemId;

    /// <summary>The file name, for tooltips and screen readers.</summary>
    public string Name => Path.GetFileName(Photo.RelativePath);

    /// <summary>The thumbnail; <see langword="null"/> while it loads, out of view or when there is none.</summary>
    [ObservableProperty]
    public partial IImage? Thumbnail { get; private set; }

    /// <summary>Whether the photo has no thumbnail, so a placeholder shows instead.</summary>
    [ObservableProperty]
    public partial bool NoPreview { get; private set; }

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
}

/// <summary>One line of the viewer's details panel.</summary>
/// <param name="Label">What the value is, such as "Camera".</param>
/// <param name="Value">The value, or "Unknown".</param>
internal sealed record PhotoDetail(string Label, string Value);
