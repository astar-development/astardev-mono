using Avalonia.Controls;

namespace AStarDev.CloudSync.UI.Duplicates.Views;

/// <summary>Shows the Duplicates screen: one page of groups of identical files. <c>ViewLocator</c> creates it for <c>DuplicatesViewModel</c>.</summary>
public partial class DuplicatesView : UserControl
{
    /// <summary>Builds the controls declared in <c>DuplicatesView.axaml</c>.</summary>
    public DuplicatesView() => InitializeComponent();
}
