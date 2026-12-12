using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AStarDev.PhotoManager.Photos;

/// <summary>The full-size viewer over a photo list: the photo, its details, stepping with the arrow keys, and starring or hiding it. Shown while a photo is open.</summary>
public partial class PhotoViewerView : UserControl
{
    private PhotoListViewModel? list;

    /// <summary>Loads the view declared in <c>PhotoViewerView.axaml</c>.</summary>
    public PhotoViewerView() => InitializeComponent();

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (list is not null) list.PropertyChanged -= FocusTheViewer;
        list = DataContext as PhotoListViewModel;
        if (list is not null) list.PropertyChanged += FocusTheViewer;
    }

    // The arrow keys step through the photos only while the viewer has focus.
    private void FocusTheViewer(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PhotoListViewModel.IsViewerOpen) && list is { IsViewerOpen: true }) Dispatcher.UIThread.Post(() => Viewer.Focus());
    }
}
