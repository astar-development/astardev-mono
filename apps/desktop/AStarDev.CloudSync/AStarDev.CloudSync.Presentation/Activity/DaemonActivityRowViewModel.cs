using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Localisation;

namespace AStarDev.CloudSync.Presentation.Activity;

/// <summary>One daemon activity as text. Every number comes from the daemon's <see cref="ActivityView"/>; the only work done here is wording and formatting.</summary>
/// <remarks>Words the activity for display.</remarks>
/// <param name="activity">What the daemon reported.</param>
/// <param name="localisation">Supplies every text.</param>
/// <param name="culture">Formats the percentage and the time left.</param>
internal sealed class DaemonActivityRowViewModel(ActivityView activity, ILocalisationService localisation, ICultureService culture)
{
    /// <summary>The state and the job name, for example "Initial check: OneDrive".</summary>
    public string Title { get; } = FormatTitle(activity, localisation);

    /// <summary>The count, with the total and percentage when the daemon gave them.</summary>
    public string ProgressText { get; } = FormatProgress(activity, localisation, culture);

    /// <summary>The daemon's percentage, 0 when it gave none; see <see cref="HasPercent"/>.</summary>
    public double Percent { get; } = activity.Percent ?? 0;

    /// <summary>Whether the daemon gave a percentage, so a progress bar means something.</summary>
    public bool HasPercent { get; } = activity.Percent is not null;

    /// <summary>The daemon's time estimate in words; <see langword="null"/> when it gave none.</summary>
    public string? EtaText { get; } = activity.EtaSeconds is { } seconds ? localisation.Format(CommonText.TimeRemaining, ("time", culture.FormatDuration(TimeSpan.FromSeconds(seconds), localisation))) : null;

    /// <summary>The wait before the next try; <see langword="null"/> unless the daemon is waiting.</summary>
    public string? RetryText { get; } = activity.RetryInSeconds is { } retry ? localisation.FormatCount(ActivityText.Daemon_Retry, retry, ("seconds", retry)) : null;

    /// <summary>Why the user must act; <see langword="null"/> when nothing is needed.</summary>
    public string? ActionRequiredText { get; } = FormatActionRequired(activity, localisation);

    private static string FormatTitle(ActivityView activity, ILocalisationService localisation)
        => localisation.Format(ActivityText.Daemon_Row, ("state", localisation.Get(LocalisationKey.From($"Activity.Daemon.State.{activity.State}"))), ("name", activity.Name));

    private static string FormatProgress(ActivityView activity, ILocalisationService localisation, ICultureService culture)
        => activity.ItemsTotal is { } total && activity.Percent is { } percent
            ? localisation.FormatCount(ActivityText.Daemon_Progress, total, ("done", activity.ItemsDone), ("total", total), ("percent", culture.FormatPercent(percent)))
            : localisation.FormatCount(ActivityText.Daemon_ProgressNoTotal, activity.ItemsDone, ("done", activity.ItemsDone));

    private static string? FormatActionRequired(ActivityView activity, ILocalisationService localisation)
        => activity.ActionRequired
            ? localisation.Get(activity.SignInRequired ? ActivityText.Daemon_SignInRequired : ActivityText.Daemon_ActionRequired)
            : null;
}
