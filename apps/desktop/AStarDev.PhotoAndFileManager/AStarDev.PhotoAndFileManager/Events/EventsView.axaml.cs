using AStarDev.PhotoAndFileManager.Photos;
using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.Events;

/// <summary>The events screen: thumbnails load as covers and photos come into view.</summary>
public partial class EventsView : UserControl
{
    /// <summary>Builds the view.</summary>
    public EventsView()
    {
        InitializeComponent();
        MomentList.ElementPrepared += (_, e) =>
        {
            if (ViewModel is { } events && e.Element.DataContext is MomentViewModel { Cover: { } cover }) events.ShowThumbnail(cover);
        };
        MomentList.ElementClearing += (_, e) =>
        {
            if (e.Element.DataContext is MomentViewModel { Cover: { } cover }) EventsViewModel.HideThumbnail(cover);
        };
        PhotoList.ContainerPrepared += (_, e) =>
        {
            if (ViewModel is { } events && e.Container.DataContext is PhotoTile tile) events.ShowThumbnail(tile);
        };
        PhotoList.ContainerClearing += (_, e) =>
        {
            if (e.Container.DataContext is PhotoTile tile) EventsViewModel.HideThumbnail(tile);
        };
    }

    private EventsViewModel? ViewModel => DataContext as EventsViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { Moments.Count: 0 } events) events.RefreshCommand.Execute(null);
    }
}
