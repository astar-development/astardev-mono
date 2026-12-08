using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Providers;

namespace AStarDev.CloudSync.Presentation.Dashboard;

/// <summary>The one map from a health state to its trust level, which gives colour and icon, and to its words. The Dashboard, Providers, Diagnostics and the status bar all use it.</summary>
internal static class HealthPresentation
{
    /// <summary>The level of a health the daemon reports for a check or for the provider connection.</summary>
    public static TrustLevel LevelOf(ProviderHealthState health) => health switch
    {
        ProviderHealthState.Healthy => TrustLevel.Healthy,
        ProviderHealthState.Degraded => TrustLevel.Degraded,
        _ => TrustLevel.Critical
    };

    /// <summary>The level of one account's health.</summary>
    public static TrustLevel LevelOf(ProviderHealth health) => health switch
    {
        ProviderHealth.Healthy => TrustLevel.Healthy,
        ProviderHealth.Syncing => TrustLevel.Active,
        ProviderHealth.Warning or ProviderHealth.AuthenticationRequired => TrustLevel.Attention,
        _ => TrustLevel.Critical
    };

    /// <summary>The words for one account's health: those of its level, except where the state says more than the level does.</summary>
    public static LocalisationKey LabelOf(ProviderHealth health) => health switch
    {
        ProviderHealth.AuthenticationRequired => ProvidersText.Health_AuthenticationRequired,
        ProviderHealth.Offline => ProvidersText.Health_Offline,
        _ => LabelOf(LevelOf(health))
    };

    /// <summary>The words for a level.</summary>
    public static LocalisationKey LabelOf(TrustLevel level) => LocalisationKey.From($"Common.Trust.{level}");
}
