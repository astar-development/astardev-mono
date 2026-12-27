using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.Duplicates;

/// <summary>
/// The duplicate review screen. Only sets in view exist; each loads its thumbnails when it comes into view and cancels them when it leaves.
/// The next page loads when the list scrolls within a screen of the end.
/// </summary>
public partial class DuplicateReviewView : UserControl
{
    /// <summary>Loads the view declared in <c>DuplicateReviewView.axaml</c> and follows the list's scrolling and recycling.</summary>
    public DuplicateReviewView()
    {
        InitializeComponent();
        SetList.ElementPrepared += (_, e) =>
        {
            if (ViewModel is { } review && e.Element.DataContext is ReviewSetViewModel set) review.ShowThumbnails(set);
        };
        SetList.ElementClearing += (_, e) =>
        {
            if (e.Element.DataContext is ReviewSetViewModel set) DuplicateReviewViewModel.HideThumbnails(set);
        };
        Scroller.ScrollChanged += (_, _) =>
        {
            if (ViewModel is { HasMore: true } review && Scroller.Offset.Y + (2 * Scroller.Viewport.Height) >= Scroller.Extent.Height) review.LoadMoreCommand.Execute(null);
        };
    }

    private DuplicateReviewViewModel? ViewModel => DataContext as DuplicateReviewViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { Sets.Count: 0 } review) review.RefreshCommand.Execute(null);
    }
}
