using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.Classification.Screen;

/// <summary>The Classifications screen: the terms with their files and edit forms, or the suggested words, under the reclassify, export and import buttons.</summary>
public partial class ClassificationsView : UserControl
{
    /// <summary>Loads the view declared in <c>ClassificationsView.axaml</c>.</summary>
    public ClassificationsView() => InitializeComponent();
}
