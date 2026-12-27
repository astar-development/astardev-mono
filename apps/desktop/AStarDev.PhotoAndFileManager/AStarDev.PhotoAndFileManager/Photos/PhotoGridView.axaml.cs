using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.Photos;

/// <summary>
/// The virtualised photo grid and the viewer (<see cref="PhotoViewerView"/>) over it. Only tiles in view exist; each loads its thumbnail when it comes into view and cancels it when it leaves.
/// The next page loads when the grid scrolls within a screen of the end.
/// </summary>
public partial class PhotoGridView : UserControl
{
    /// <summary>Loads the view declared in <c>PhotoGridView.axaml</c> and follows the grid's scrolling and recycling.</summary>
    public PhotoGridView()
    {
        InitializeComponent();
        Grid.ElementPrepared += (_, e) =>
        {
            if (ViewModel is { } grid && e.Element.DataContext is PhotoTile tile) _ = grid.ShowThumbnailAsync(tile);
        };
        Grid.ElementClearing += (_, e) =>
        {
            if (e.Element.DataContext is PhotoTile tile) PhotoListViewModel.HideThumbnail(tile);
        };
        Scroller.ScrollChanged += (_, _) => LoadMoreNearTheEnd();
    }

    private PhotoGridViewModel? ViewModel => DataContext as PhotoGridViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { } grid && grid.Photos.Count == 0) grid.LoadMoreCommand.Execute(null);
    }

    private void LoadMoreNearTheEnd()
    {
        if (ViewModel is { HasMore: true } grid && Scroller.Offset.Y + (2 * Scroller.Viewport.Height) >= Scroller.Extent.Height) grid.LoadMoreCommand.Execute(null);
    }
}
