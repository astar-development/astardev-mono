using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.Cleanup;

/// <summary>The clean-up review: a tab per kind of clutter, adjustable thresholds, keep or list the ticked files, and export the removal list.</summary>
public partial class CleanupReviewView : UserControl
{
    /// <summary>Builds the view; thumbnails load as files come into view and more files load near the end of the list.</summary>
    public CleanupReviewView()
    {
        InitializeComponent();
        ItemList.ElementPrepared += (_, e) =>
        {
            if (ViewModel is { } review && e.Element.DataContext is CleanupItemViewModel item) review.ShowThumbnail(item);
        };
        ItemList.ElementClearing += (_, e) =>
        {
            if (e.Element.DataContext is CleanupItemViewModel item) CleanupReviewViewModel.HideThumbnail(item);
        };
        Scroller.ScrollChanged += (_, _) =>
        {
            if (ViewModel is { HasMore: true } review && Scroller.Offset.Y + (2 * Scroller.Viewport.Height) >= Scroller.Extent.Height) review.LoadMoreCommand.Execute(null);
        };
    }

    private CleanupReviewViewModel? ViewModel => DataContext as CleanupReviewViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { Items.Count: 0 } review) review.RefreshCommand.Execute(null);
    }
}
