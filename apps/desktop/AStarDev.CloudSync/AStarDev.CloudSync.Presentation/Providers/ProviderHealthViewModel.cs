using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Dashboard;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Providers;

namespace AStarDev.CloudSync.Presentation.Providers;

/// <summary>One <see cref="ProviderHealth"/> as colour, icon and text together. <c>ProviderHealthView</c> draws it.</summary>
/// <param name="health">The state shown.</param>
/// <param name="text">The words shown beside the icon.</param>
internal sealed class ProviderHealthViewModel(ProviderHealth health, string text) : ViewModelBase
{
    /// <summary>The state shown.</summary>
    public ProviderHealth Health => health;

    /// <summary>The words shown beside the icon.</summary>
    public string Text => text;

    /// <summary>The theme resource key of the brush, for example <c>Trust.Critical.Brush</c>.</summary>
    public string ColourKey => $"Trust.{HealthPresentation.LevelOf(health)}.Brush";

    /// <summary>The resource key of the icon geometry. Each trust level has its own shape, and the words differ per state, so colour is never the only signal.</summary>
    public string IconKey => $"Icon.Trust.{HealthPresentation.LevelOf(health)}";

    internal static ProviderHealthViewModel For(ProviderHealth health, ILocalisationService localisation) => new(health, localisation.Get(HealthPresentation.LabelOf(health)));
}
