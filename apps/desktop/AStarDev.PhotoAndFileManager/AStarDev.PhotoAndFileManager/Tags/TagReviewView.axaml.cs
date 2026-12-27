using AStarDev.PhotoAndFileManager.Photos;
using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.Tags;

/// <summary>
/// The AI tag review: a virtualised grid of tags waiting for review, each with its photo, label, score and accept and reject buttons, with the viewer over it.
/// Tiles load their thumbnails while in view; more tags load when the grid scrolls within a screen of the end.
/// </summary>
public partial class TagReviewView : UserControl
{
    /// <summary>Loads the view declared in <c>TagReviewView.axaml</c> and follows the grid's scrolling and recycling.</summary>
    public TagReviewView()
    {
        InitializeComponent();
        Grid.ElementPrepared += (_, e) =>
        {
            if (ViewModel is { } review && e.Element.DataContext is TagReviewItem item) _ = review.ShowThumbnailAsync(item.Tile);
        };
        Grid.ElementClearing += (_, e) =>
        {
            if (e.Element.DataContext is TagReviewItem item) PhotoListViewModel.HideThumbnail(item.Tile);
        };
        Scroller.ScrollChanged += (_, _) =>
        {
            if (ViewModel is { HasMore: true } review && Scroller.Offset.Y + (2 * Scroller.Viewport.Height) >= Scroller.Extent.Height) review.LoadMoreCommand.Execute(null);
        };
    }

    private TagReviewViewModel? ViewModel => DataContext as TagReviewViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        ViewModel?.RefreshCommand.Execute(null);
    }
}
