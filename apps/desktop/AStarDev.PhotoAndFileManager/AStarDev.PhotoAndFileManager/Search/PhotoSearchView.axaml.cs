using AStarDev.PhotoAndFileManager.Photos;
using Avalonia;
using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.Search;

/// <summary>
/// Photo search: the filters above a virtualised photo grid of the results, with the viewer (<see cref="PhotoViewerView"/>) over it.
/// Tiles load their thumbnails while in view; more results load when the grid scrolls within a screen of the end.
/// </summary>
public partial class PhotoSearchView : UserControl
{
    /// <summary>Loads the view declared in <c>PhotoSearchView.axaml</c> and follows the grid's scrolling and recycling.</summary>
    public PhotoSearchView()
    {
        InitializeComponent();
        Grid.ElementPrepared += (_, e) =>
        {
            if (ViewModel is { } search && e.Element.DataContext is PhotoTile tile) _ = search.ShowThumbnailAsync(tile);
        };
        Grid.ElementClearing += (_, e) =>
        {
            if (e.Element.DataContext is PhotoTile tile) PhotoListViewModel.HideThumbnail(tile);
        };
        Scroller.ScrollChanged += (_, _) => LoadMoreNearTheEnd();
    }

    private PhotoSearchViewModel? ViewModel => DataContext as PhotoSearchViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        ViewModel?.StartCommand.Execute(null);
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // Each time the screen opens: the categories come with the copy from CloudSync and change with every classification.
        if (ViewModel is { StartCommand.IsRunning: false } search) search.StartCommand.Execute(null);
    }

    private void LoadMoreNearTheEnd()
    {
        if (ViewModel is { HasMore: true } search && Scroller.Offset.Y + (2 * Scroller.Viewport.Height) >= Scroller.Extent.Height) search.LoadMoreCommand.Execute(null);
    }
}
