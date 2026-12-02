using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Dashboard;
using AStarDev.CloudSync.UI.Presentation;

namespace AStarDev.CloudSync.UI.Home;

/// <summary>One status shown as colour, icon and text together. Reuse it for any health badge; <see cref="Views.StatusIndicatorView"/> draws it.</summary>
/// <remarks>Creates an indicator.</remarks>
/// <param name="level">Chooses the colour and icon.</param>
/// <param name="text">The words shown beside the icon. Blank text becomes the name of <paramref name="level"/>, so the text is never empty.</param>
public sealed class StatusIndicatorViewModel(TrustLevel level, string text) : ViewModelBase
{
    /// <summary>The trust level this indicator shows.</summary>
    public TrustLevel Level { get; } = level;

    /// <summary>The words shown beside the icon. Never blank.</summary>
    public string Text { get; } = string.IsNullOrWhiteSpace(text) ? level.ToString() : text;

    /// <summary>The theme resource key of the brush, for example <c>Trust.Healthy.Brush</c>. The active theme decides the actual colour.</summary>
    public string ColourKey => $"Trust.{Level}.Brush";

    /// <summary>The resource key of the icon geometry, for example <c>Icon.Trust.Healthy</c>. Each level has a different shape.</summary>
    public string IconKey => $"Icon.Trust.{Level}";

    internal static StatusIndicatorViewModel For(TrustLevel level, ILocalisationService localisation) => new(level, localisation.Get(LocalisationKey.From($"Common.Trust.{level}")));
}
