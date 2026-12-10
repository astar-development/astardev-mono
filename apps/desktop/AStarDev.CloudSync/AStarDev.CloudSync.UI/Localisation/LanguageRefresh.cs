using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.UI.Home;
using AStarDev.CloudSync.UI.Onboarding;
using AStarDev.CloudSync.Presentation.Providers;

namespace AStarDev.CloudSync.UI.Localisation;

/// <summary>Redraws the open window in the new language whenever the language changes. Constructing it starts the listening, so resolve it once at startup.</summary>
internal sealed class LanguageRefresh
{
    /// <summary>Starts listening to the language.</summary>
    /// <param name="localisation">Each change of its language refreshes the view models below.</param>
    /// <param name="screens">Every screen; each reads its texts again.</param>
    /// <param name="main">The window's view model, whose rail entries are rebuilt.</param>
    /// <param name="onboarding">The first-run flow, which may be drawn over the window.</param>
    /// <param name="navigation">The current screen is shown again, so rows built from daemon data are rebuilt in the new language.</param>
    /// <param name="connect">The sign-in view model the flow and the Providers screen share, whose item count text is read again.</param>
    public LanguageRefresh(ILocalisationService localisation, IEnumerable<IScreen> screens, MainViewModel main, OnboardingViewModel onboarding, INavigationService navigation, ConnectViewModel connect)
    {
        ViewModelBase[] refreshed = [.. screens.OfType<ViewModelBase>(), main, main.StatusBar, onboarding, connect];
        localisation.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(ILocalisationService.Language)) return;

            foreach (var viewModel in refreshed)
                viewModel.RefreshTexts();
            _ = navigation.Navigate(navigation.Current.Id, navigation.CurrentTargetId);
        };
    }
}
