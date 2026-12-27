using AStarDev.PhotoAndFileManager.Photos;
using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.Albums;

/// <summary>The albums screen.</summary>
public partial class AlbumsView : UserControl
{
    /// <summary>Builds the view and loads thumbnails as rows and tiles come into sight.</summary>
    public AlbumsView()
    {
        InitializeComponent();
        Grid.ElementPrepared += (_, e) =>
        {
            if (ViewModel is { } albums && e.Element.DataContext is PhotoTile tile) _ = albums.ShowThumbnailAsync(tile);
        };
        Grid.ElementClearing += (_, e) =>
        {
            if (e.Element.DataContext is PhotoTile tile) PhotoListViewModel.HideThumbnail(tile);
        };
        AlbumList.ContainerPrepared += (_, e) =>
        {
            if (ViewModel is { } albums && e.Container.DataContext is AlbumRowViewModel { Cover: { } cover }) _ = albums.ShowThumbnailAsync(cover);
        };
        Scroller.ScrollChanged += (_, _) =>
        {
            if (ViewModel is { HasMore: true } albums && Scroller.Offset.Y + (2 * Scroller.Viewport.Height) >= Scroller.Extent.Height) albums.LoadMoreCommand.Execute(null);
        };
    }

    private AlbumsViewModel? ViewModel => DataContext as AlbumsViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { Albums.Count: 0 } albums) albums.RefreshCommand.Execute(null);
    }
}
