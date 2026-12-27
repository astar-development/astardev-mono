using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.People;

/// <summary>The people screen: cards of people to name, merge or ignore, and an opened person's faces to split off or mark as not a person. Faces render while in view.</summary>
public partial class PeopleView : UserControl
{
    /// <summary>Loads the view declared in <c>PeopleView.axaml</c> and renders faces as the grids show them.</summary>
    public PeopleView()
    {
        InitializeComponent();
        Cards.ElementPrepared += (_, e) =>
        {
            if (ViewModel is { } people && e.Element.DataContext is PersonCardViewModel card) _ = people.ShowFaceAsync(card);
        };
        FaceGrid.ElementPrepared += (_, e) =>
        {
            if (ViewModel is { } people && e.Element.DataContext is FaceTileViewModel tile) _ = people.ShowFaceAsync(tile);
        };
    }

    private PeopleViewModel? ViewModel => DataContext as PeopleViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        ViewModel?.RefreshCommand.Execute(null);
    }
}
