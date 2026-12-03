using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.ComponentModel;
using AStarDev.CloudSync.UI.Connection;
using AStarDev.CloudSync.UI.Dashboard;
using AStarDev.CloudSync.UI.Presentation;

namespace AStarDev.CloudSync.UI.Home;

/// <summary>The permanent status bar. Shows the daemon's provider health, queue activity, error state and last activity while the daemon link is up, and unknown values, never the last ones, while it is down.</summary>
public sealed partial class StatusBarViewModel : ViewModelBase
{
    private readonly IStatusSource source;
    private readonly ILocalisationService localisation;
    private readonly ICultureService culture;

    internal StatusBarViewModel(IStatusSource source, ILocalisationService localisation, ICultureService culture)
    {
        this.source = source;
        this.localisation = localisation;
        this.culture = culture;
        ConnectionText = source.StatusText;
        ProviderHealth = Unknown();
        QueueActivityText = localisation.Get(StatusBarText.QueueActivity_Unknown);
        ErrorStateText = localisation.Get(StatusBarText.ErrorState_Unknown);
        LastActivityText = localisation.Get(StatusBarText.LastActivity_Unknown);
        source.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>The state of the daemon link as text, so it stays visible on every screen.</summary>
    [ObservableProperty]
    public partial string ConnectionText { get; private set; }

    /// <summary>The daemon's provider health, shown as colour, icon and text. Critical with unknown text when the link is down.</summary>
    [ObservableProperty]
    public partial StatusIndicatorViewModel ProviderHealth { get; private set; }

    /// <summary>How many operations wait or run, or unknown when the link is down.</summary>
    [ObservableProperty]
    public partial string QueueActivityText { get; private set; }

    /// <summary>How many operations wait for a decision, none, or unknown when the link is down.</summary>
    [ObservableProperty]
    public partial string ErrorStateText { get; private set; }

    /// <summary>The time of the latest sync progress, none before any, or unknown when the link is down.</summary>
    [ObservableProperty]
    public partial string LastActivityText { get; private set; }

    /// <summary>Says that syncing is paused; empty while it is not, or unknown.</summary>
    [ObservableProperty]
    public partial string SyncPausedText { get; private set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Also rebuilds every status text from the latest status.</remarks>
    public override void RefreshTexts()
    {
        Refresh();
        base.RefreshTexts();
    }

    private void Refresh()
    {
        ConnectionText = source.StatusText;
        if (source.State == ConnectionState.Connected && source.SyncStatus is Option<SyncStatusView>.Some status) Show(status.Value);
        else ShowUnknown();
    }

    private void Show(SyncStatusView status)
    {
        var level = LevelOf(status.ProviderHealth);
        ProviderHealth = new StatusIndicatorViewModel(level, localisation.Format(StatusBarText.ProviderHealth, ("state", localisation.Get(LocalisationKey.From($"Common.Trust.{level}")))));
        QueueActivityText = localisation.Format(StatusBarText.QueueActivity, ("count", status.QueueDepth));
        SyncPausedText = status.IsPaused ? localisation.Get(StatusBarText.SyncPaused) : string.Empty;
        ErrorStateText = status.ErrorCount == 0 ? localisation.Get(StatusBarText.ErrorState_None) : localisation.Format(StatusBarText.ErrorState, ("count", status.ErrorCount));
        LastActivityText = status.LastActivityAt is { } at ? localisation.Format(StatusBarText.LastActivity, ("time", culture.FormatTime(at.ToLocalTime()))) : localisation.Get(StatusBarText.LastActivity_None);
    }

    private void ShowUnknown()
    {
        ProviderHealth = Unknown();
        QueueActivityText = localisation.Get(StatusBarText.QueueActivity_Unknown);
        SyncPausedText = string.Empty;
        ErrorStateText = localisation.Get(StatusBarText.ErrorState_Unknown);
        LastActivityText = localisation.Get(StatusBarText.LastActivity_Unknown);
    }

    private StatusIndicatorViewModel Unknown() => new(TrustLevel.Critical, localisation.Get(StatusBarText.ProviderHealth_Unknown));

    private static TrustLevel LevelOf(ProviderHealthState health) => health switch
    {
        ProviderHealthState.Healthy => TrustLevel.Healthy,
        ProviderHealthState.Degraded => TrustLevel.Degraded,
        _ => TrustLevel.Critical
    };
}
