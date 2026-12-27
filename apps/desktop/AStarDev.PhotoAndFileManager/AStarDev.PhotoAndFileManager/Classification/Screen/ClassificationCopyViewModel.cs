using System.Globalization;
using AStarDev.PhotoAndFileManager.Classification.Copying;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.PhotoAndFileManager.Classification.Screen;

/// <summary>The copy of CloudSync's terms and tags as the Classifications screen shows it: what it waits for, how far it is, and afterwards how much was sent and stored.</summary>
internal sealed partial class ClassificationCopyViewModel : ObservableObject
{
    private readonly ClassificationCopy copy;
    private readonly LocalisationService localisation;
    private readonly CultureInfo culture;

    /// <summary>Follows <paramref name="copy"/>.</summary>
    /// <param name="copy">Copies the terms and tags.</param>
    /// <param name="ready">Says when the terms can be shown and changed.</param>
    /// <param name="localisation">The texts.</param>
    /// <param name="culture">Formats the counts.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public ClassificationCopyViewModel(ClassificationCopy copy, ClassificationReady ready, LocalisationService localisation, CultureInfo culture, Action<Action> post)
    {
        this.copy = copy;
        this.localisation = localisation;
        this.culture = culture;
        copy.Changed += () => post(Show);
        ready.Changed += () => post(() => IsReady = true);
        IsReady = ready.IsReady;
        Show();
    }

    /// <summary>Whether the photo and file manager holds the terms itself, so they can be shown and changed.</summary>
    [ObservableProperty]
    public partial bool IsReady { get; private set; }

    /// <summary>What the copy waits for, how far it is, or how it ended.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    private void Show()
    {
        var status = copy.Status;
        StatusText = status.State switch
        {
            CopyState.WaitingForCloudSync => localisation.Get(ClassificationsText.CopyWaitingForCloudSync),
            CopyState.WaitingForIndex => localisation.Get(ClassificationsText.CopyWaitingForIndex),
            CopyState.Copying => localisation.Format(ClassificationsText.CopyRunning, ("sent", Number(status.TagsSent)), ("total", Number(status.TagsTotal))),
            CopyState.Failed => localisation.Format(ClassificationsText.CopyFailed, ("reason", status.Reason)),
            CopyState.Incomplete => localisation.Format(ClassificationsText.CopyIncomplete, ("counts", Counts(status)), ("reason", status.TagsWithoutFile > 0
                ? localisation.Format(ClassificationsText.CopyReasonFiles, ("count", Number(status.TagsWithoutFile)))
                : localisation.Get(ClassificationsText.CopyReasonChanged))),
            CopyState.Complete => localisation.Format(ClassificationsText.CopyComplete, ("counts", Counts(status))),
            CopyState.NotNeeded when status.TermsStored > 0 => localisation.Format(ClassificationsText.CopyStopped, ("counts", Counts(status))),
            CopyState.NotNeeded => localisation.Get(ClassificationsText.CopyNotNeeded),
            _ => localisation.Get(ClassificationsText.Loading)
        };
    }

    private string Counts(CopyStatus status) => localisation.Format(ClassificationsText.CopyCounts, ("termsSent", Number(status.TermsSent)), ("termsStored", Number(status.TermsStored)),
        ("tagsSent", Number(status.TagsSent)), ("tagsStored", Number(status.TagsStored)));

    private string Number(long value) => value.ToString("N0", culture);
}
