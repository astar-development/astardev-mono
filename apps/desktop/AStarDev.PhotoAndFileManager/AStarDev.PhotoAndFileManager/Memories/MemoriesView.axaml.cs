using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.Memories;

/// <summary>The day's memories under their headings, with the shared viewer over them.</summary>
public partial class MemoriesView : UserControl
{
    /// <summary>Loads the view declared in <c>MemoriesView.axaml</c>.</summary>
    public MemoriesView() => InitializeComponent();

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is MemoriesViewModel { Sections.Count: 0 } memories) memories.LoadCommand.Execute(null);
    }
}
