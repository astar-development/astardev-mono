using System.Collections.Specialized;
using System.ComponentModel;
using AStarDev.PhotoAndFileManager.Photos;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AStarDev.PhotoAndFileManager.Timeline;

/// <summary>
/// The timeline: zoom buttons, jump to a date and the filters above the days (or the years or months), with the scrubber down the side and the viewer over them.
/// Tiles load their thumbnails while in view; more days load when the list scrolls within a screen of the end.
/// </summary>
public partial class TimelineView : UserControl
{
    private TimelineViewModel? watched;

    /// <summary>Loads the view declared in <c>TimelineView.axaml</c> and follows the scrolling.</summary>
    public TimelineView()
    {
        InitializeComponent();
        DaysScroller.ScrollChanged += (_, _) => LoadMoreNearTheEnd();
    }

    private TimelineViewModel? ViewModel => DataContext as TimelineViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (watched is not null)
        {
            watched.PropertyChanged -= OnViewModelChanged;
            watched.Days.CollectionChanged -= OnDaysChanged;
        }

        watched = ViewModel;
        if (watched is null) return;

        watched.PropertyChanged += OnViewModelChanged;
        watched.Days.CollectionChanged += OnDaysChanged;
        watched.StartCommand.Execute(null);
    }

    private void OnTilePrepared(object? sender, ItemsRepeaterElementPreparedEventArgs e)
    {
        if (ViewModel is { } timeline && e.Element.DataContext is PhotoTile tile) _ = timeline.ShowThumbnailAsync(tile);
    }

    private void OnTileClearing(object? sender, ItemsRepeaterElementClearingEventArgs e)
    {
        if (e.Element.DataContext is PhotoTile tile) PhotoListViewModel.HideThumbnail(tile);
    }

    private void OnBucketPrepared(object? sender, ItemsRepeaterElementPreparedEventArgs e)
    {
        if (ViewModel is { } timeline && e.Element.DataContext is TimelineBucketTile bucket) _ = timeline.ShowThumbnailAsync(bucket.Cover);
    }

    private void OnBucketClearing(object? sender, ItemsRepeaterElementClearingEventArgs e)
    {
        if (e.Element.DataContext is TimelineBucketTile bucket) PhotoListViewModel.HideThumbnail(bucket.Cover);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TimelineViewModel.ScrollTarget) || ViewModel is not { ScrollTarget: { } target } timeline) return;

        var index = timeline.Buckets.IndexOf(target);
        if (index >= 0) Dispatcher.UIThread.Post(() => BucketGrid.GetOrCreateElement(index).BringIntoView(), DispatcherPriority.Background);
    }

    private void OnDaysChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // A jump or a refresh starts the list again, so show it from the top.
        if (e.Action == NotifyCollectionChangedAction.Reset) DaysScroller.Offset = default(Vector);
    }

    private void LoadMoreNearTheEnd()
    {
        if (ViewModel is { HasMore: true } timeline && DaysScroller.Offset.Y + (2 * DaysScroller.Viewport.Height) >= DaysScroller.Extent.Height) timeline.LoadMoreCommand.Execute(null);
    }
}
