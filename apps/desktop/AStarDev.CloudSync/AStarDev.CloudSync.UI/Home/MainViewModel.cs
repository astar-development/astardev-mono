using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Home;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.UI.Navigation;
using AStarDev.CloudSync.UI.Onboarding;
using AStarDev.CloudSync.UI.Startup;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.UI.Home;

/// <summary>State behind <see cref="Views.MainWindow"/>: the navigation rail, the screen in the content area and the status bar.</summary>
public sealed class MainViewModel : ViewModelBase
{
    private readonly INavigationService navigation;
    private readonly ConnectionViewModel connection;
    private readonly Dictionary<ScreenId, IScreen> screensById;

    /// <summary>Creates the view model and follows the navigation service.</summary>
    /// <param name="navigation">Decides the content. Navigating from anywhere updates <see cref="Content"/> and <see cref="SelectedDestination"/>.</param>
    /// <param name="screens">Every registered screen. The primary ones become <see cref="Destinations"/>.</param>
    /// <param name="statusBar">The permanent status bar.</param>
    /// <param name="onboarding">The first-run flow, drawn over the window while it is active.</param>
    /// <param name="connection">The daemon link; the starting up screen covers the window until it has connected once.</param>
    /// <param name="startup">The startup step messages; the starting up screen also stays until the last one has been held long enough to read.</param>
    /// <param name="loginStartup">The start at login switch, which Settings and onboarding both show.</param>
    internal MainViewModel(
        INavigationService navigation,
        IEnumerable<IScreen> screens,
        StatusBarViewModel statusBar,
        OnboardingViewModel onboarding,
        ConnectionViewModel connection,
        StartupMessagesViewModel startup,
        LoginStartupViewModel loginStartup)
    {
        LoginStartup = loginStartup;
        this.connection = connection;
        Startup = startup;
        connection.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(ConnectionViewModel.HasConnected) or nameof(ConnectionViewModel.StartupTimedOut)) RaiseStarting();
        };
        startup.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(StartupMessagesViewModel.IsHolding)) RaiseStarting();
        };
        this.navigation = navigation;
        StatusBar = statusBar;
        Onboarding = onboarding;
        screensById = screens.ToDictionary(screen => screen.Id);
        Destinations = DestinationsOf(screensById);
        BackCommand = new RelayCommand(() => _ = navigation.Navigate(ScreenId.Settings));
        navigation.Navigated += (_, _) =>
        {
            OnPropertyChanged(nameof(Content));
            OnPropertyChanged(nameof(IsAdvancedScreen));
            OnPropertyChanged(nameof(SelectedDestination));
        };
    }

    /// <summary>The rail entries in display order: Dashboard, Queue, Conflicts, Activity, History, Providers, Settings.</summary>
    public IReadOnlyList<DestinationViewModel> Destinations { get; private set; }

    /// <inheritdoc/>
    /// <remarks>Also rebuilds <see cref="Destinations"/> from the screens' titles.</remarks>
    public override void RefreshTexts()
    {
        Destinations = DestinationsOf(screensById);
        base.RefreshTexts();
    }

    private static List<DestinationViewModel> DestinationsOf(Dictionary<ScreenId, IScreen> screens) => [.. ScreenIds.Primary.Select(id => new DestinationViewModel(id, screens[id].Title, screens[id].Glyph))];

    /// <summary>The screen shown in the content area.</summary>
    public IScreen Content => navigation.Current;

    /// <summary>The highlighted rail entry: the current screen, or Settings while an advanced screen is shown. Setting it navigates; <see langword="null"/> is ignored.</summary>
    public DestinationViewModel? SelectedDestination
    {
        get => Destinations.FirstOrDefault(destination => destination.Id == ScreenIds.RailEntryOf(navigation.Current.Id));
        set
        {
            if (value is not null) _ = navigation.Navigate(value.Id);
        }
    }

    /// <summary>True while Metrics, Logs, Traces or Diagnostics is shown, so the window offers a way back to Settings.</summary>
    public bool IsAdvancedScreen => navigation.Current.Id != ScreenIds.RailEntryOf(navigation.Current.Id);

    /// <summary>Returns from an advanced screen to Settings.</summary>
    public IRelayCommand BackCommand { get; }

    /// <summary>The permanent status bar.</summary>
    public StatusBarViewModel StatusBar { get; }

    internal OnboardingViewModel Onboarding { get; }

    /// <summary>The start at login switch, desktop-only, shown in Settings' General category and on the onboarding review step.</summary>
    internal LoginStartupViewModel LoginStartup { get; }

    internal StartupMessagesViewModel Startup { get; }

    /// <summary>True until the first connect to a daemon that has finished starting and the last startup message has been held; the window shows the starting up screen instead of the dashboard.</summary>
    public bool IsStarting => !connection.HasConnected || Startup.IsHolding;

    /// <summary>True while <see cref="IsStarting"/> and the startup timeout has not yet passed.</summary>
    public bool IsStartupWaiting => IsStarting && !connection.StartupTimedOut;

    /// <summary>True while <see cref="IsStarting"/> and the startup timeout has passed, so the screen says the daemon cannot be reached.</summary>
    public bool IsStartupFailed => IsStarting && connection.StartupTimedOut;

    private void RaiseStarting()
    {
        OnPropertyChanged(nameof(IsStarting));
        OnPropertyChanged(nameof(IsStartupWaiting));
        OnPropertyChanged(nameof(IsStartupFailed));
    }
}
