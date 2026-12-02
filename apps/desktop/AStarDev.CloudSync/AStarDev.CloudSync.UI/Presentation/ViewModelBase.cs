using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.CloudSync.UI.Presentation;

/// <summary>Base for every view model: supplies change notification and marks the type as one <see cref="ViewLocator"/> resolves a view for.</summary>
public abstract class ViewModelBase : ObservableObject
{
    /// <summary>Reads every localised text again after the language changes. The base announces a change of every property; a view model keeping texts from its construction overrides it to rebuild them, then calls the base.</summary>
    public virtual void RefreshTexts() => OnPropertyChanged(string.Empty);
}
