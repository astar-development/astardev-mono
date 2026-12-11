using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AStarDev.PhotoManager.Photos;

/// <summary>
/// The virtualised photo grid and the viewer over it. Only tiles in view exist; each loads its thumbnail when it comes into view and cancels it when it leaves.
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
            if (e.Element.DataContext is PhotoTile tile) PhotoGridViewModel.HideThumbnail(tile);
        };
        Scroller.ScrollChanged += (_, _) => LoadMoreNearTheEnd();
    }

    private PhotoGridViewModel? ViewModel => DataContext as PhotoGridViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is not { } grid) return;

        grid.PropertyChanged += FocusTheViewer;
        if (grid.Photos.Count == 0) grid.LoadMoreCommand.Execute(null);
    }

    private void LoadMoreNearTheEnd()
    {
        if (ViewModel is { HasMore: true } grid && Scroller.Offset.Y + (2 * Scroller.Viewport.Height) >= Scroller.Extent.Height) grid.LoadMoreCommand.Execute(null);
    }

    // The arrow keys step through the photos only while the viewer has focus.
    private void FocusTheViewer(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PhotoGridViewModel.IsViewerOpen) && ViewModel is { IsViewerOpen: true }) Dispatcher.UIThread.Post(() => Viewer.Focus());
    }
}
