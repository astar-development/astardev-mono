using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Presentation;
using AStarDev.CloudSync.UI.Home;

namespace AStarDev.CloudSync.UI.Operations;

/// <summary>One operation as a list row: localised type, status shown as colour, icon and text, and culture-formatted time.</summary>
/// <remarks>Creates a row for <paramref name="entry"/>, formatting dates and numbers with the culture service and texts with localisation.</remarks>
internal sealed class OperationRowViewModel(OperationEntry entry, ILocalisationService localisation, ICultureService culture) : ViewModelBase
{

    /// <summary>The raw operation behind this row.</summary>
    public OperationEntry Entry { get; } = entry;

    /// <summary>Localised name of the operation type.</summary>
    public string TypeText { get; } = localisation.Get(LocalisationKey.From($"Operations.Type.{entry.Type}"));

    /// <summary>The status as colour, icon and text together, so the outcome never rests on colour alone.</summary>
    public StatusIndicatorViewModel Status { get; } = new StatusIndicatorViewModel(OperationStatusLevel.Of(entry.Status), localisation.Get(LocalisationKey.From($"Operations.Status.{entry.Status}")));

    /// <summary>The recorded date in the short pattern of the active culture.</summary>
    public string Date { get; } = culture.FormatDate(entry.Timestamp);

    /// <summary>The recorded time of day in the short pattern of the active culture.</summary>
    public string Time { get; } = culture.FormatTime(entry.Timestamp);

    /// <summary>The item size in bytes with the digit grouping of the active culture.</summary>
    public string SizeText { get; } = culture.FormatNumber(entry.SizeBytes);
}
