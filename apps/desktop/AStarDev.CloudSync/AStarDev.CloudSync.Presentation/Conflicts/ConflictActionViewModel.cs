using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Localisation;

namespace AStarDev.CloudSync.Presentation.Conflicts;

/// <summary>One resolution button of the Conflicts screen.</summary>
internal sealed class ConflictActionViewModel(ConflictChoice choice, ILocalisationService localisation) : ViewModelBase
{
    private bool isEnabled;

    /// <summary>The decision the button requests.</summary>
    public ConflictChoice Choice => choice;

    /// <summary>Localised button text. It also says when the choice is the safest one, so the promotion never depends on colour.</summary>
    public string Label => localisation.Get(LocalisationKey.From($"Conflicts.Action.{choice}"));

    /// <summary>False while no conflict is focused or ticked, so there is nothing to decide for.</summary>
    public bool IsEnabled
    {
        get => isEnabled;
        set => SetProperty(ref isEnabled, value);
    }
}
