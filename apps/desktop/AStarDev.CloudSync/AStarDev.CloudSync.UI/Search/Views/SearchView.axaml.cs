using Avalonia.Controls;

namespace AStarDev.CloudSync.UI.Search.Views;

/// <summary>Shows the Search screen: the filters and one page of results. <c>ViewLocator</c> creates it for <c>SearchViewModel</c>.</summary>
public partial class SearchView : UserControl
{
    /// <summary>Builds the controls declared in <c>SearchView.axaml</c>.</summary>
    public SearchView() => InitializeComponent();
}
